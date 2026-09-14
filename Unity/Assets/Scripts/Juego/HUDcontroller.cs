using UnityEngine;
using TMPro;

// pacientes rescatados/muertos, daño acumulado a la casa y turno actual.
public class HUDController : MonoBehaviour
{
    public SimulationConnection connection;

    [Header("Global Stats")]
    public TMP_Text victimasRescatadasText;
    public TMP_Text victimasMuertasText;
    public TMP_Text danoCasaText;
    public TMP_Text turnoText;

    // Refresca el HUD a partir del último estado disponible en la conexión.

    public void UpdateHUD()
    {
        if (connection.currentResponse == null || connection.currentResponse.state == null)
        {
            return;
        }

        SimulationState state = connection.currentResponse.state;

        UpdateStats(state);
    }

    // Coloca cada estadística global del estado a su texto correspondiente.

    private void UpdateStats(SimulationState state)
    {
        if (victimasRescatadasText != null)
        {
            victimasRescatadasText.text = state.patients_rescued + "/7";
        }

        if (victimasMuertasText != null)
        {
            victimasMuertasText.text = state.patients_killed + "/4";
        }

        if (danoCasaText != null)
        {
            danoCasaText.text = state.house_damage + "/24";
        }

        if (turnoText != null)
        {
            turnoText.text = state.turn.ToString();
        }
    }

}
