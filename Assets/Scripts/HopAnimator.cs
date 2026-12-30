using UnityEngine;

/// <summary>
/// Klockowa animacja chodu: cały model podskakuje i lekko się spłaszcza przy lądowaniu.
/// Rusza tylko wyglądem, a nie fizyką postaci.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class HopAnimator : MonoBehaviour
{
    [SerializeField] Transform model;
    [SerializeField] float hopHeight = 0.28f;
    [SerializeField] float hopLength = 1.6f;    // metry na jeden podskok
    [SerializeField, Range(0f, 0.4f)] float squash = 0.14f;

    CharacterController controller;
    float phase;    // 0 = na ziemi, 0.5 = najwyżej, 1 = lądowanie

    void Awake()
    {
        controller = GetComponent<CharacterController>();
    }

    void Update()
    {
        Vector3 velocity = controller.velocity;
        velocity.y = 0f;
        float speed = velocity.magnitude;

        if (speed > 0.3f && controller.isGrounded)
            phase = Mathf.Repeat(phase + speed / hopLength * Time.deltaTime, 1f);
        else if (phase > 0f)
            phase = Mathf.MoveTowards(phase, 1f, 3f * Time.deltaTime) % 1f; // dokończ podskok

        float height = Mathf.Sin(phase * Mathf.PI);
        float stretch = phase > 0f ? Mathf.Lerp(1f - squash, 1f + squash * 0.5f, height) : 1f;
        model.localPosition = Vector3.up * (height * hopHeight);
        model.localScale = new Vector3(2f - stretch, stretch, 2f - stretch);
    }
}
