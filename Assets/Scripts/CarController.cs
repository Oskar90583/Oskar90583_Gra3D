using UnityEngine;

/// <summary>Zręcznościowy model jazdy oparty na czterech komponentach WheelCollider.</summary>
[RequireComponent(typeof(Rigidbody))]
public class CarController : MonoBehaviour
{
    [Header("Koła: przód L, przód P, tył L, tył P")]
    [SerializeField] WheelCollider[] wheels = new WheelCollider[4];
    [SerializeField] Transform[] wheelVisuals = new Transform[4];

    [Header("Jazda")]
    [SerializeField] float motorTorque = 600f;      // na każde koło
    [SerializeField] float brakeTorque = 2200f;
    [SerializeField] float maxSpeed = 24f;          // m/s (ok. 86 km/h)
    [SerializeField] float maxReverseSpeed = 8f;
    [SerializeField] float maxSteerAngle = 32f;
    [SerializeField] float steerAngleAtMaxSpeed = 9f;
    [SerializeField] float steerSpeed = 120f;       // stopnie na sekundę

    [Header("Stabilność")]
    [SerializeField] Vector3 centerOfMass = new Vector3(0f, 0.35f, 0f);
    [SerializeField] float downforce = 60f;
    [SerializeField] float gripRear = 1.8f;
    [SerializeField] float gripRearHandbrake = 0.8f;

    Rigidbody body;
    float steerAngle;

    /// <summary>Czy gracz siedzi za kierownicą.</summary>
    public bool IsDriven { get; set; }

    /// <summary>Prędkość wzdłuż auta w m/s; ujemna oznacza cofanie.</summary>
    public float ForwardSpeed => Vector3.Dot(body.linearVelocity, transform.forward);
    public float SpeedKmh => body.linearVelocity.magnitude * 3.6f;

    void Awake()
    {
        body = GetComponent<Rigidbody>();
        body.centerOfMass = centerOfMass;
    }

    void Update()
    {
        if (IsDriven && GameInput.ResetCar) ResetUpright();
        UpdateWheelVisuals();
    }

    void FixedUpdate()
    {
        Vector2 input = IsDriven ? GameInput.Move : Vector2.zero;
        bool handbrake = IsDriven && GameInput.SpaceHeld;
        float speed = ForwardSpeed;

        float motor = 0f;
        float brake = 0f;

        if (!IsDriven)
        {
            brake = brakeTorque;                                    // zaparkowane auto stoi
        }
        else if (input.y > 0f)
        {
            if (speed < -1f) brake = brakeTorque;                   // najpierw wyhamuj cofanie
            else if (speed < maxSpeed) motor = motorTorque;
        }
        else if (input.y < 0f)
        {
            if (speed > 1f) brake = brakeTorque;                    // S podczas jazdy = hamulec
            else if (speed > -maxReverseSpeed) motor = -motorTorque * 0.6f;
        }
        else
        {
            brake = brakeTorque * 0.08f;                            // delikatne hamowanie silnikiem
        }

        // Im szybciej jedziemy, tym mniejszy skręt kół - auto się nie wywraca.
        float speedRatio = Mathf.Clamp01(Mathf.Abs(speed) / maxSpeed);
        float steerLimit = Mathf.Lerp(maxSteerAngle, steerAngleAtMaxSpeed, speedRatio);
        steerAngle = Mathf.MoveTowards(steerAngle, input.x * steerLimit, steerSpeed * Time.fixedDeltaTime);

        for (int i = 0; i < wheels.Length; i++)
        {
            bool front = i < 2;
            if (front) wheels[i].steerAngle = steerAngle;
            wheels[i].motorTorque = handbrake ? 0f : motor;
            wheels[i].brakeTorque = handbrake && !front ? brakeTorque * 1.5f : brake;

            if (!front)
            {
                // Hamulec ręczny zmniejsza przyczepność tyłu, co pozwala na poślizg.
                WheelFrictionCurve side = wheels[i].sidewaysFriction;
                side.stiffness = handbrake ? gripRearHandbrake : gripRear;
                wheels[i].sidewaysFriction = side;
            }
        }

        body.AddForce(-transform.up * (downforce * Mathf.Abs(speed)));
    }

    /// <summary>Stawia auto na kołach w miejscu, w którym się znajduje.</summary>
    public void ResetUpright()
    {
        PlaceAt(body.position + Vector3.up, transform.eulerAngles.y);
    }

    public void PlaceAt(Vector3 position, float yaw)
    {
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.position = position;
        body.rotation = Quaternion.Euler(0f, yaw, 0f);
    }

    void UpdateWheelVisuals()
    {
        for (int i = 0; i < wheels.Length; i++)
        {
            wheels[i].GetWorldPose(out Vector3 position, out Quaternion rotation);
            wheelVisuals[i].SetPositionAndRotation(position, rotation);
        }
    }
}
