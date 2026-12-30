using UnityEngine;
using UnityEngine.UI;

/// <summary>Interfejs gracza: czas, cel, komunikaty, podpowiedzi, prędkość i strzałka do celu.</summary>
public class HUDController : MonoBehaviour
{
    [SerializeField] Text timerText;
    [SerializeField] Text objectiveTitle;
    [SerializeField] Text objectiveText;
    [SerializeField] Text messageText;
    [SerializeField] Text promptText;
    [SerializeField] Text speedText;
    [SerializeField] Text distanceText;
    [SerializeField] RectTransform arrow;
    [SerializeField] GameObject pausePanel;
    [SerializeField] Transform cameraTransform;

    float messageTimeLeft;
    string carPrompt = "";
    string missionPrompt = "";

    void Update()
    {
        if (messageTimeLeft > 0f)
        {
            messageTimeLeft -= Time.deltaTime;
            if (messageTimeLeft <= 0f) messageText.text = "";
        }
    }

    public void SetTimer(float seconds)
    {
        // Ostatnie 10 sekund na czerwono.
        timerText.color = seconds <= 10f ? new Color(1f, 0.35f, 0.3f) : Color.white;
        int whole = Mathf.CeilToInt(seconds);
        timerText.text = $"{whole / 60:00}:{whole % 60:00}";
    }

    public void HideTimer() => timerText.text = "";

    public void SetObjective(string title, string description)
    {
        objectiveTitle.text = title;
        objectiveText.text = description;
    }

    public void ShowMessage(string text, Color color, float duration)
    {
        messageText.text = text;
        messageText.color = color;
        messageTimeLeft = duration;
    }

    public void SetCarPrompt(string text)
    {
        carPrompt = text;
        RefreshPrompt();
    }

    public void SetMissionPrompt(string text)
    {
        missionPrompt = text;
        RefreshPrompt();
    }

    // Podpowiedź o aucie ma pierwszeństwo, bo bez auta nie da się przyjąć zadania.
    void RefreshPrompt() => promptText.text = carPrompt != "" ? carPrompt : missionPrompt;

    public void SetSpeed(bool visible, float kmh) => speedText.text = visible ? $"{kmh:0} km/h" : "";

    /// <summary>Obraca strzałkę w stronę celu względem kierunku kamery.</summary>
    public void SetTarget(Vector3 worldPosition, float distance)
    {
        distanceText.text = $"{distance:0} m";
        Vector3 toTarget = Vector3.ProjectOnPlane(worldPosition - cameraTransform.position, Vector3.up);
        Vector3 forward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up);
        float angle = Vector3.SignedAngle(forward, toTarget, Vector3.up);
        arrow.localRotation = Quaternion.Euler(0f, 0f, -angle);
    }

    public void SetPaused(bool paused) => pausePanel.SetActive(paused);
}
