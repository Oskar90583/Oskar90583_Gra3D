using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Jedno miejsce, w którym odczytujemy klawiaturę i mysz (nowy Input System).
/// Dzięki temu zmiana klawiszy wymaga edycji tylko tego pliku.
/// </summary>
public static class GameInput
{
    /// <summary>Gdy gra jest zapauzowana, sterowanie zwraca zera.</summary>
    public static bool Blocked;

    static bool Ready => !Blocked && Keyboard.current != null;

    /// <summary>x: A/D (lewo/prawo), y: W/S (przód/tył). Działają też strzałki.</summary>
    public static Vector2 Move
    {
        get
        {
            if (!Ready) return Vector2.zero;
            Keyboard k = Keyboard.current;
            Vector2 v = Vector2.zero;
            if (k.wKey.isPressed || k.upArrowKey.isPressed) v.y += 1f;
            if (k.sKey.isPressed || k.downArrowKey.isPressed) v.y -= 1f;
            if (k.dKey.isPressed || k.rightArrowKey.isPressed) v.x += 1f;
            if (k.aKey.isPressed || k.leftArrowKey.isPressed) v.x -= 1f;
            return v;
        }
    }

    /// <summary>Ruch myszy w tej klatce (w pikselach).</summary>
    public static Vector2 Look
    {
        get
        {
            if (Blocked || Mouse.current == null || Cursor.lockState != CursorLockMode.Locked)
                return Vector2.zero;
            return Mouse.current.delta.ReadValue();
        }
    }

    public static bool Sprint => Ready && Keyboard.current.leftShiftKey.isPressed;
    public static bool SpaceHeld => Ready && Keyboard.current.spaceKey.isPressed;          // hamulec ręczny
    public static bool SpacePressed => Ready && Keyboard.current.spaceKey.wasPressedThisFrame; // skok
    public static bool EnterExit => Ready && Keyboard.current.fKey.wasPressedThisFrame;    // wsiądź / wysiądź
    public static bool Interact => Ready && Keyboard.current.eKey.wasPressedThisFrame;     // przyjmij zadanie
    public static bool ResetCar => Ready && Keyboard.current.rKey.wasPressedThisFrame;     // postaw auto na koła

    // Pauza musi działać także wtedy, gdy sterowanie jest zablokowane.
    public static bool Pause => Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
}
