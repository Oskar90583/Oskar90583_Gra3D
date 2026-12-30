using UnityEngine;

/// <summary>Kamera TPP: krąży wokół celu za pomocą myszy i nie wchodzi w ściany.</summary>
public class ThirdPersonCamera : MonoBehaviour
{
    [SerializeField] float sensitivity = 0.1f;
    [SerializeField] float minPitch = 5f;
    [SerializeField] float maxPitch = 75f;
    [SerializeField] float collisionRadius = 0.3f;

    [Header("Podążanie za autem")]
    [SerializeField] float autoFollowDelay = 1.5f;  // po tylu sekundach bez ruchu myszy
    [SerializeField] float autoFollowSpeed = 2.5f;

    Transform target;
    CarController car;          // null, gdy gracz idzie pieszo
    float height;
    float distance;
    float currentDistance;
    float yaw;
    float pitch = 32f;    // widok z góry, jak na makietę
    float idleTime;

    // Postać, auto, drzewa i latarnie są na warstwie "Ignore Raycast", więc kamera o nie nie zahacza.
    int obstacleMask;

    void Awake()
    {
        obstacleMask = ~LayerMask.GetMask("Ignore Raycast");
    }

    public void SetTarget(Transform newTarget, CarController newCar, float newHeight, float newDistance)
    {
        target = newTarget;
        car = newCar;
        height = newHeight;
        distance = newDistance;
        currentDistance = newDistance;
        yaw = newTarget.eulerAngles.y;
    }

    // LateUpdate: kamera rusza się dopiero po ruchu postaci i auta.
    void LateUpdate()
    {
        if (target == null || Time.timeScale == 0f) return;

        Vector2 look = GameInput.Look * sensitivity;
        yaw += look.x;
        pitch = Mathf.Clamp(pitch - look.y, minPitch, maxPitch);

        idleTime = look.sqrMagnitude > 0.0001f ? 0f : idleTime + Time.deltaTime;
        if (car != null && idleTime > autoFollowDelay && car.ForwardSpeed > 2f)
            yaw = Mathf.LerpAngle(yaw, target.eulerAngles.y, autoFollowSpeed * Time.deltaTime);

        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 pivot = target.position + Vector3.up * height;
        Vector3 back = rotation * Vector3.back;

        // Jeśli między celem a kamerą jest ściana, przysuń kamerę.
        float wanted = distance;
        if (Physics.SphereCast(pivot, collisionRadius, back, out RaycastHit hit, distance,
                obstacleMask, QueryTriggerInteraction.Ignore))
            wanted = hit.distance;

        // Przysuwamy od razu, oddalamy płynnie.
        currentDistance = wanted < currentDistance
            ? wanted
            : Mathf.Lerp(currentDistance, wanted, 6f * Time.deltaTime);

        transform.SetPositionAndRotation(pivot + back * currentDistance, rotation);
    }
}
