using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Moving between buttons with the stick, d-pad or keys, the same way in every menu. A press moves once straight
/// away. Holding it waits a moment and then repeats, like the pause menu, so a slightly long tap never skips a button.
/// </summary>
public class MenuNavigation
{
    public const float HoldDelay = 0.35f;
    public const float RepeatRate = 0.12f;

    private Vector2Int heldDirection;
    private float nextMoveTime;

    // Whether to move in this direction now. Unscaled time, so it also works while a local match is paused.
    public bool ShouldMove(Vector2Int direction)
    {
        if (direction == Vector2Int.zero)
        {
            heldDirection = direction;
            return false;
        }

        bool isHeld = direction == heldDirection;
        if (isHeld && Time.unscaledTime < nextMoveTime) return false;

        heldDirection = direction;
        nextMoveTime = Time.unscaledTime + (isHeld ? RepeatRate : HoldDelay);
        return true;
    }

    // The left stick, or the d-pad while the stick isn't being pushed
    public static Vector2 Read(Gamepad pad)
    {
        if (pad == null) return Vector2.zero;

        Vector2 stick = pad.leftStick.ReadValue();
        return stick.sqrMagnitude < 0.01f ? pad.dpad.ReadValue() : stick;
    }

    // The arrow keys or WASD
    public static Vector2 Read(Keyboard keyboard)
    {
        if (keyboard == null) return Vector2.zero;

        return new Vector2(
            (keyboard.rightArrowKey.isPressed || keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.leftArrowKey.isPressed || keyboard.aKey.isPressed ? 1f : 0f),
            (keyboard.upArrowKey.isPressed || keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.downArrowKey.isPressed || keyboard.sKey.isPressed ? 1f : 0f));
    }

    // Up, down, left or right, whichever the input is mostly pushed towards, or none inside the deadzone
    public static Vector2Int ToDirection(Vector2 input, float deadzone)
    {
        if (input.magnitude < deadzone) return Vector2Int.zero;

        return Mathf.Abs(input.x) > Mathf.Abs(input.y)
            ? new Vector2Int(input.x > 0f ? 1 : -1, 0)
            : new Vector2Int(0, input.y > 0f ? 1 : -1);
    }

    // For a button with no link in that direction: the nearest target that's roughly that way from it, or -1.
    // positionOf gives a target's screen position, or null for one that can't be moved to.
    public static int ClosestInDirection(Vector2 from, Vector2Int direction, int targetCount, Func<int, Vector2?> positionOf)
    {
        int best = -1;
        float bestScore = float.MaxValue;

        for (int i = 0; i < targetCount; ++i)
        {
            Vector2? position = positionOf(i);
            if (position == null) continue;

            Vector2 offset = position.Value - from;
            float along = Vector2.Dot(offset, direction);
            float across = Mathf.Abs(offset.x * direction.y - offset.y * direction.x);

            // Only ones ahead, and not too far off to the side. One in line with it wins over a nearer one at an angle.
            if (along <= 1f || across > along * 2f) continue;

            float score = along + across * 5f;
            if (score < bestScore)
            {
                bestScore = score;
                best = i;
            }
        }

        return best;
    }
}
