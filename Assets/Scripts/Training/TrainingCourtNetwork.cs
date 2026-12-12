using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

// What the training court shows. The host builds it each frame, and online sends it to clients.
public class CourtView
{
    public struct Card
    {
        public int PlayerID;
        public bool Shown;
        public bool Done;
        public string Button;
        public string Progress;
        public string DoneLabel;
        public string Tip; // Null for no tip
        public bool MarkerShown;
        public Vector3 MarkerPosition;
    }

    public bool Started; // Everyone has loaded in and the drills have begun
    public bool PracticeBallsInUse = true;
    public bool ShowCards;
    public string Title = "";
    public string Instructions = "";
    public readonly List<Card> Cards = new();

    public void Write(FastBufferWriter writer)
    {
        writer.WriteValueSafe(Started);
        writer.WriteValueSafe(PracticeBallsInUse);
        writer.WriteValueSafe(ShowCards);
        writer.WriteValueSafe(Title ?? "");
        writer.WriteValueSafe(Instructions ?? "");

        writer.WriteValueSafe(Cards.Count);
        foreach (Card card in Cards)
        {
            writer.WriteValueSafe(card.PlayerID);
            writer.WriteValueSafe(card.Shown);
            writer.WriteValueSafe(card.Done);
            writer.WriteValueSafe(card.Button ?? "");
            writer.WriteValueSafe(card.Progress ?? "");
            writer.WriteValueSafe(card.DoneLabel ?? "");
            writer.WriteValueSafe(card.Tip != null);
            writer.WriteValueSafe(card.Tip ?? "");
            writer.WriteValueSafe(card.MarkerShown);
            writer.WriteValueSafe(card.MarkerPosition);
        }
    }

    public static CourtView Read(FastBufferReader reader)
    {
        CourtView view = new();
        reader.ReadValueSafe(out view.Started);
        reader.ReadValueSafe(out view.PracticeBallsInUse);
        reader.ReadValueSafe(out view.ShowCards);
        reader.ReadValueSafe(out view.Title);
        reader.ReadValueSafe(out view.Instructions);

        reader.ReadValueSafe(out int count);
        for (int i = 0; i < count; i++)
        {
            Card card = new();
            reader.ReadValueSafe(out card.PlayerID);
            reader.ReadValueSafe(out card.Shown);
            reader.ReadValueSafe(out card.Done);
            reader.ReadValueSafe(out card.Button);
            reader.ReadValueSafe(out card.Progress);
            reader.ReadValueSafe(out card.DoneLabel);
            reader.ReadValueSafe(out bool hasTip);
            reader.ReadValueSafe(out string tip);
            card.Tip = hasTip ? tip : null;
            reader.ReadValueSafe(out card.MarkerShown);
            reader.ReadValueSafe(out card.MarkerPosition);
            view.Cards.Add(card);
        }

        return view;
    }
}

// The training court's messages between the host and clients online
public static class TrainingCourtNetwork
{
    private const string beginMessage = "TrainingCourt.Begin";
    private const string endMessage = "TrainingCourt.End";
    private const string viewMessage = "TrainingCourt.View";
    private const string skipMessage = "TrainingCourt.Skip";

    private static NetworkManager listeningTo;

    // Called from the tutorial screen, which is the only way into the shared court, and again by the court
    public static void Listen()
    {
        NetworkManager manager = NetworkManager.Singleton;
        if (manager == null || !manager.IsListening || manager == listeningTo) return;
        listeningTo = manager;

        CustomMessagingManager messaging = manager.CustomMessagingManager;
        if (manager.IsServer)
        {
            messaging.RegisterNamedMessageHandler(skipMessage, (sender, _) => TrainingCourt.SkipFromClient(sender));
        }
        else
        {
            messaging.RegisterNamedMessageHandler(beginMessage, (_, _) => TrainingCourt.BeginFromHost());
            messaging.RegisterNamedMessageHandler(endMessage, (_, _) => TrainingCourt.EndFromHost());
            messaging.RegisterNamedMessageHandler(viewMessage, (_, reader) => TrainingCourt.ViewFromHost(CourtView.Read(reader)));
        }
    }

    // Begin and End go out just before the host loads a scene. Same delivery as scene loads, so they arrive first.
    public static void SendBegin() => SendToClients(beginMessage, null, NetworkDelivery.ReliableSequenced);
    public static void SendEnd() => SendToClients(endMessage, null, NetworkDelivery.ReliableSequenced);
    public static void SendView(byte[] view) => SendToClients(viewMessage, view, NetworkDelivery.ReliableFragmentedSequenced);

    public static void SendSkip()
    {
        NetworkManager manager = NetworkManager.Singleton;
        if (manager == null || !manager.IsConnectedClient) return;

        using FastBufferWriter writer = new(1, Allocator.Temp);
        manager.CustomMessagingManager.SendNamedMessage(skipMessage, NetworkManager.ServerClientId, writer);
    }

    public static byte[] Serialize(CourtView view)
    {
        using FastBufferWriter writer = new(1024, Allocator.Temp, 65536);
        view.Write(writer);
        return writer.ToArray();
    }

    // To every client but the host, which shows its own
    private static void SendToClients(string message, byte[] payload, NetworkDelivery delivery)
    {
        NetworkManager manager = NetworkManager.Singleton;
        if (manager == null || !manager.IsServer) return;

        List<ulong> clients = new();
        foreach (ulong clientId in manager.ConnectedClientsIds)
        {
            if (clientId != NetworkManager.ServerClientId) clients.Add(clientId);
        }
        if (clients.Count == 0) return;

        int size = payload != null ? payload.Length : 0;
        using FastBufferWriter writer = new(Mathf.Max(size, 1), Allocator.Temp, Mathf.Max(size, 1) + 16);
        if (payload != null) writer.WriteBytesSafe(payload);
        manager.CustomMessagingManager.SendNamedMessage(message, clients, writer, delivery);
    }
}
