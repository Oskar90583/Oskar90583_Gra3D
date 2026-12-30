using UnityEngine;

/// <summary>Wsiadanie i wysiadanie, pauza, kursor oraz ratunek po wypadnięciu z mapy.</summary>
public class GameManager : MonoBehaviour
{
    [SerializeField] PlayerController player;
    [SerializeField] CarController car;
    [SerializeField] ThirdPersonCamera tppCamera;
    [SerializeField] HUDController hud;
    [SerializeField] float enterDistance = 3.5f;
    [SerializeField] float fallLimit = -5f;

    [Header("Kamera: wysokość celu i odległość")]
    [SerializeField] Vector2 walkCamera = new Vector2(1.2f, 11f);
    [SerializeField] Vector2 carCamera = new Vector2(1.2f, 17f);

    Vector3 playerStart, carStart;
    float playerStartYaw, carStartYaw;
    bool paused;

    public bool InCar { get; private set; }

    /// <summary>Czy auto całkowicie stoi (poniżej 0,5 km/h, na liczniku 0).</summary>
    public bool CarStopped => car.SpeedKmh < 0.5f;

    /// <summary>Pozycja gracza niezależnie od tego, czy idzie, czy jedzie.</summary>
    public Vector3 ActorPosition => InCar ? car.transform.position : player.transform.position;

    void Start()
    {
        playerStart = player.transform.position;
        playerStartYaw = player.transform.eulerAngles.y;
        carStart = car.transform.position;
        carStartYaw = car.transform.eulerAngles.y;

        SetPaused(false);
        FollowPlayer();
    }

    void Update()
    {
        if (GameInput.Pause) SetPaused(!paused);
        if (paused) return;

        bool nearCar = !InCar &&
            Vector3.Distance(player.transform.position, car.transform.position) < enterDistance;

        if (GameInput.EnterExit)
        {
            if (InCar) ExitCar();
            else if (nearCar) EnterCar();
        }

        hud.SetCarPrompt(!InCar && nearCar ? "F - wsiądź do samochodu" : "");
        hud.SetSpeed(InCar, car.SpeedKmh);
        RescueIfFallen();
    }

    void EnterCar()
    {
        InCar = true;
        car.IsDriven = true;
        player.gameObject.SetActive(false);
        tppCamera.SetTarget(car.transform, car, carCamera.x, carCamera.y);
    }

    void ExitCar()
    {
        if (car.SpeedKmh > 10f)
        {
            hud.ShowMessage("Najpierw zwolnij", Color.white, 1.5f);
            return;
        }
        if (!TryFindExit(out Vector3 exit))
        {
            hud.ShowMessage("Brak miejsca, żeby wysiąść", Color.white, 1.5f);
            return;
        }

        InCar = false;
        car.IsDriven = false;
        player.gameObject.SetActive(true);
        player.Teleport(exit, car.transform.eulerAngles.y);
        FollowPlayer();
    }

    /// <summary>Szuka wolnego miejsca obok auta: z lewej, z prawej, z tyłu, z przodu.</summary>
    bool TryFindExit(out Vector3 exit)
    {
        Vector3 forward = Vector3.ProjectOnPlane(car.transform.forward, Vector3.up).normalized;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3[] offsets = { -right * 1.9f, right * 1.9f, -forward * 3.2f, forward * 3.2f };

        foreach (Vector3 offset in offsets)
        {
            Vector3 feet = car.transform.position + offset + Vector3.up * 0.3f;
            // Kapsuła wielkości postaci: jeśli nic jej nie dotyka, można tu stanąć.
            if (!Physics.CheckCapsule(feet + Vector3.up * 0.45f, feet + Vector3.up * 1.4f, 0.4f,
                    Physics.AllLayers, QueryTriggerInteraction.Ignore))
            {
                exit = feet;
                return true;
            }
        }
        exit = Vector3.zero;
        return false;
    }

    void FollowPlayer()
    {
        tppCamera.SetTarget(player.transform, null, walkCamera.x, walkCamera.y);
    }

    // Mapę otaczają niewidzialne ściany; to dodatkowe zabezpieczenie.
    void RescueIfFallen()
    {
        if (car.transform.position.y < fallLimit) car.PlaceAt(carStart, carStartYaw);
        if (!InCar && player.transform.position.y < fallLimit) player.Teleport(playerStart, playerStartYaw);
    }

    void SetPaused(bool value)
    {
        paused = value;
        GameInput.Blocked = value;
        Time.timeScale = value ? 0f : 1f;
        Cursor.lockState = value ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = value;
        hud.SetPaused(value);
    }

    void OnDestroy()
    {
        // Wartości statyczne przetrwałyby zmianę sceny, więc je przywracamy.
        Time.timeScale = 1f;
        GameInput.Blocked = false;
    }
}
