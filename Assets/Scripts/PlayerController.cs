using UnityEngine;

/// <summary>Poruszanie się postacią pieszo, względem kierunku kamery.</summary>
[RequireComponent(typeof(CharacterController))]
public class PlayerController : MonoBehaviour
{
    [SerializeField] Transform cameraTransform;
    [SerializeField] float walkSpeed = 4f;
    [SerializeField] float sprintSpeed = 7.5f;
    [SerializeField] float jumpHeight = 1.1f;
    [SerializeField] float gravity = -20f;
    [SerializeField] float turnSpeed = 12f;

    CharacterController controller;
    float verticalSpeed;

    void Awake()
    {
        controller = GetComponent<CharacterController>();
    }

    void Update()
    {
        // Kierunek ruchu liczymy względem kamery, ale tylko w poziomie.
        Vector2 input = Vector2.ClampMagnitude(GameInput.Move, 1f);
        Vector3 forward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
        Vector3 right = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized;
        Vector3 direction = forward * input.y + right * input.x;

        if (direction.sqrMagnitude > 0.01f)
        {
            Quaternion target = Quaternion.LookRotation(direction);
            transform.rotation = Quaternion.Slerp(transform.rotation, target, turnSpeed * Time.deltaTime);
        }

        // Mała ujemna prędkość trzyma postać przy ziemi.
        if (controller.isGrounded)
        {
            if (verticalSpeed < 0f) verticalSpeed = -2f;
            if (GameInput.SpacePressed) verticalSpeed = Mathf.Sqrt(-2f * gravity * jumpHeight);
        }
        verticalSpeed += gravity * Time.deltaTime;

        float speed = GameInput.Sprint ? sprintSpeed : walkSpeed;
        controller.Move((direction * speed + Vector3.up * verticalSpeed) * Time.deltaTime);
    }

    /// <summary>Przenosi postać. CharacterController trzeba na chwilę wyłączyć, inaczej cofnie zmianę.</summary>
    public void Teleport(Vector3 position, float yaw)
    {
        if (controller == null) controller = GetComponent<CharacterController>();
        controller.enabled = false;
        transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        controller.enabled = true;
        verticalSpeed = 0f;
    }
}
