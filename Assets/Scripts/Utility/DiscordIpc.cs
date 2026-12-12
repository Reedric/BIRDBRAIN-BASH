using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Debug = UnityEngine.Debug;

/// <summary>
/// The connection to the Discord app on this computer, used by DiscordPresence. It runs on its own thread so the
/// game never waits on Discord, and keeps retrying if Discord isn't open yet or gets restarted.
/// Discord clears the status by itself when the connection closes, like when the game quits.
/// </summary>
public class DiscordIpc
{
    private const int handshakeOp = 0;
    private const int frameOp = 1;
    private const int closeOp = 2;
    private const int pingOp = 3;
    private const int pongOp = 4;

    private const int retryMilliseconds = 15000;

    // Discord only takes about 5 status changes every 20 seconds, so quick changes wait and go out together
    private const int minMillisecondsBetweenUpdates = 4000;

    // Sending the same status again now and then notices when Discord has been closed or restarted
    private const int resendMilliseconds = 60000;

    private readonly string appId;
    private readonly int processId;
    private readonly object gate = new();
    private readonly ManualResetEvent stopped = new(false);

    private string pending; // The newest status, waiting to go out
    private string sent; // The last status sent, sent again after reconnecting
    private Stream stream;
    private bool loggedRefusal;

    public DiscordIpc(string appId)
    {
        this.appId = appId;
        processId = Process.GetCurrentProcess().Id;
        new Thread(Run) { IsBackground = true, Name = "Discord" }.Start();
    }

    // activityJson is the status as a JSON object, or "null" to clear it
    public void SetActivity(string activityJson)
    {
        lock (gate)
        {
            pending = activityJson;
            Monitor.Pulse(gate);
        }
    }

    public void Stop()
    {
        stopped.Set();
        lock (gate) Monitor.Pulse(gate);
    }

    private bool Stopping => stopped.WaitOne(0);

    private void Run()
    {
        while (!Stopping)
        {
            bool ready = false;
            try
            {
                stream = Connect();
                if (stream != null)
                {
                    ready = Handshake();
                    if (ready)
                    {
                        Debug.Log("[Discord] Connected, so your status shows on Discord.");
                        lock (gate) pending ??= sent;
                        SendUpdates();
                    }
                }
            }
            catch (Exception e)
            {
                if (ready && !Stopping) Debug.Log($"[Discord] Lost the connection to Discord ({e.Message}). Trying again soon.");
            }

            try { stream?.Dispose(); } catch { }
            stream = null;
            stopped.WaitOne(retryMilliseconds);
        }
    }

    private bool Handshake()
    {
        Write(handshakeOp, $"{{\"v\":1,\"client_id\":\"{appId}\"}}");
        (int op, string reply) = Read();
        if (op == frameOp) return true;

        // Like a wrong app ID. Logged once so it doesn't repeat every retry.
        if (!loggedRefusal) Debug.LogWarning($"[Discord] Discord turned down the connection: {reply}");
        loggedRefusal = true;
        return false;
    }

    private void SendUpdates()
    {
        DateTime lastSend = DateTime.MinValue;
        while (true)
        {
            lock (gate)
            {
                while (pending == null && !Stopping)
                {
                    if (!Monitor.Wait(gate, resendMilliseconds) && sent != null)
                        pending = sent;
                }
            }
            if (Stopping) return;

            int wait = minMillisecondsBetweenUpdates - (int)(DateTime.UtcNow - lastSend).TotalMilliseconds;
            if (wait > 0 && stopped.WaitOne(wait)) return;

            string activity;
            lock (gate)
            {
                activity = pending;
                pending = null;
                sent = activity;
            }

            Write(frameOp, $"{{\"cmd\":\"SET_ACTIVITY\",\"args\":{{\"pid\":{processId},\"activity\":{activity}}},\"nonce\":\"{Guid.NewGuid()}\"}}");
            lastSend = DateTime.UtcNow;
            ReadReply();
        }
    }

    private void ReadReply()
    {
        while (true)
        {
            (int op, string reply) = Read();
            if (op == pingOp)
            {
                Write(pongOp, reply);
                continue;
            }
            if (op == closeOp) throw new IOException("Discord closed it");
            if (reply.Contains("\"ERROR\"")) Debug.LogWarning($"[Discord] Discord didn't take the status: {reply}");
            return;
        }
    }

    // Messages are an op code and a length, then that much JSON
    private void Write(int op, string json)
    {
        byte[] body = Encoding.UTF8.GetBytes(json);
        byte[] message = new byte[8 + body.Length];
        BitConverter.GetBytes(op).CopyTo(message, 0);
        BitConverter.GetBytes(body.Length).CopyTo(message, 4);
        body.CopyTo(message, 8);
        stream.Write(message, 0, message.Length);
        stream.Flush();
    }

    private (int op, string json) Read()
    {
        byte[] header = ReadExactly(8);
        int op = BitConverter.ToInt32(header, 0);
        int length = BitConverter.ToInt32(header, 4);
        if (length < 0 || length > 1 << 20) throw new IOException("Discord sent something unexpected");
        return (op, Encoding.UTF8.GetString(ReadExactly(length)));
    }

    private byte[] ReadExactly(int count)
    {
        byte[] buffer = new byte[count];
        int read = 0;
        while (read < count)
        {
            int got = stream.Read(buffer, read, count - read);
            if (got <= 0) throw new IOException("Discord closed it");
            read += got;
        }
        return buffer;
    }

    // Discord listens on discord-ipc-0, or the next free number up to 9 if something else has it
    private static Stream Connect()
    {
        bool windows = Environment.OSVersion.Platform == PlatformID.Win32NT;
        for (int i = 0; i < 10; i++)
        {
            Stream found = windows ? ConnectPipe($"discord-ipc-{i}") : ConnectSocket($"discord-ipc-{i}");
            if (found != null) return found;
        }
        return null;
    }

    private static Stream ConnectPipe(string name)
    {
        NamedPipeClientStream pipe = new(".", name, PipeDirection.InOut);
        try
        {
            pipe.Connect(50);
            return pipe;
        }
        catch
        {
            pipe.Dispose();
            return null;
        }
    }

    private static Stream ConnectSocket(string name)
    {
        foreach (string folder in SocketFolders())
        {
            Socket socket = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            try
            {
                socket.Connect(new UnixDomainSocketEndPoint(Path.Combine(folder, name)));
                return new NetworkStream(socket, true);
            }
            catch
            {
                socket.Dispose();
            }
        }
        return null;
    }

    // Where Discord puts its socket on Mac and Linux, including the Flatpak and Snap versions
    private static IEnumerable<string> SocketFolders()
    {
        foreach (string variable in new[] { "XDG_RUNTIME_DIR", "TMPDIR", "TMP", "TEMP" })
        {
            string folder = Environment.GetEnvironmentVariable(variable);
            if (string.IsNullOrEmpty(folder)) continue;
            yield return folder;
            yield return Path.Combine(folder, "app", "com.discordapp.Discord");
            yield return Path.Combine(folder, "snap.discord");
        }
        yield return "/tmp";
    }
}
