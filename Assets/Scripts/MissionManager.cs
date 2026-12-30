using System;
using UnityEngine;

/// <summary>Opis jednego zadania. Dane ustawia się w Inspektorze na obiekcie "GameManager".</summary>
[Serializable]
public class Mission
{
    public string title;
    [TextArea] public string description;
    public Transform start;         // punkt A (żółty znacznik)
    public Transform destination;   // punkt B (zielony znacznik)
    public float timeLimit = 45f;   // sekundy
    [NonSerialized] public bool completed;
}

/// <summary>Logika zadań na czas: przyjęcie w punkcie A, dojazd do B, wygrana albo przegrana.</summary>
public class MissionManager : MonoBehaviour
{
    [SerializeField] GameManager game;
    [SerializeField] HUDController hud;
    [SerializeField] Mission[] missions = new Mission[0];
    [SerializeField] float zoneRadius = 4f;

    Mission active;
    float timeLeft;

    void Start()
    {
        RefreshMarkers();
        ShowIdle();
    }

    void Update()
    {
        if (Time.timeScale == 0f) return;
        if (active == null) UpdateIdle();
        else UpdateActive();
    }

    // --- Brak zadania: szukamy punktu A ---
    void UpdateIdle()
    {
        Mission nearest = FindNearestAvailable(out float distance);
        if (nearest == null) return;

        hud.SetTarget(nearest.start.position, distance);

        if (distance > zoneRadius)
        {
            hud.SetMissionPrompt("");
            return;
        }

        if (!game.InCar)
        {
            hud.SetMissionPrompt("Wróć tu samochodem, żeby przyjąć zadanie");
            return;
        }

        // Paczkę można odebrać dopiero po całkowitym zatrzymaniu auta.
        if (!game.CarStopped)
        {
            hud.SetMissionPrompt("Zatrzymaj samochód, żeby odebrać paczkę");
            return;
        }

        hud.SetMissionPrompt($"E - przyjmij: {nearest.title} ({nearest.timeLimit:0} s)");
        if (GameInput.Interact) Begin(nearest);
    }

    // --- Zadanie trwa: odliczamy czas i sprawdzamy punkt B ---
    void UpdateActive()
    {
        timeLeft -= Time.deltaTime;
        float distance = FlatDistance(game.ActorPosition, active.destination.position);
        hud.SetTimer(Mathf.Max(0f, timeLeft));
        hud.SetTarget(active.destination.position, distance);

        bool arrived = distance <= zoneRadius;
        hud.SetMissionPrompt(arrived && !game.InCar ? "Towar jest w aucie - dojedź tu samochodem" : "");

        if (arrived && game.InCar) Finish(true);
        else if (timeLeft <= 0f) Finish(false);
    }

    void Begin(Mission mission)
    {
        active = mission;
        timeLeft = mission.timeLimit;
        hud.SetMissionPrompt("");
        hud.SetObjective(mission.title, mission.description);
        hud.ShowMessage("Start! Jedź do zielonego znacznika", Color.white, 2.5f);
        RefreshMarkers();
    }

    void Finish(bool success)
    {
        if (success)
        {
            active.completed = true;
            hud.ShowMessage($"ZADANIE WYKONANE\nZapas czasu: {timeLeft:0.0} s", new Color(0.45f, 1f, 0.5f), 4f);
        }
        else
        {
            hud.ShowMessage("ZADANIE NIEUDANE\nSkończył się czas - spróbuj ponownie", new Color(1f, 0.45f, 0.4f), 4f);
        }

        active = null;
        hud.HideTimer();

        if (missions.Length > 0 && CompletedCount() == missions.Length)
        {
            hud.ShowMessage("WSZYSTKIE ZADANIA WYKONANE!\nMożesz zagrać je od nowa", new Color(1f, 0.85f, 0.3f), 6f);
            foreach (Mission m in missions) m.completed = false;
        }

        RefreshMarkers();
        ShowIdle();
    }

    void ShowIdle()
    {
        hud.HideTimer();
        hud.SetMissionPrompt("");
        hud.SetObjective($"Wykonane zadania: {CompletedCount()}/{missions.Length}",
            "Wsiądź do samochodu i podjedź do żółtego znacznika.");
    }

    /// <summary>Bez zadania widać dostępne punkty A, w trakcie zadania tylko punkt B.</summary>
    void RefreshMarkers()
    {
        foreach (Mission m in missions)
        {
            m.start.gameObject.SetActive(active == null && !m.completed);
            m.destination.gameObject.SetActive(active == m);
        }
    }

    Mission FindNearestAvailable(out float bestDistance)
    {
        Mission best = null;
        bestDistance = float.MaxValue;
        foreach (Mission m in missions)
        {
            if (m.completed) continue;
            float d = FlatDistance(game.ActorPosition, m.start.position);
            if (d < bestDistance)
            {
                bestDistance = d;
                best = m;
            }
        }
        return best;
    }

    int CompletedCount()
    {
        int count = 0;
        foreach (Mission m in missions)
            if (m.completed) count++;
        return count;
    }

    static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = b.y = 0f;
        return Vector3.Distance(a, b);
    }
}
