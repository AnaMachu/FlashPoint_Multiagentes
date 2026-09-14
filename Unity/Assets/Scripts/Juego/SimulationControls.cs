using UnityEngine;

public class SimulationControls : MonoBehaviour
{
    public SimulationConnection connection;

    // Reinicia la simulación 
    public void Reset()
    {
        StartCoroutine(connection.ResetSimulation());
    }

    // Hace que juegue el doctor que tiene el turno
    public void StepDoctor()
    {
        StartCoroutine(connection.StepDoctor());
    }

    // Hace que avance la parte del entorno
    public void StepEnvironment()
    {
        StartCoroutine(connection.StepEnvironment());
    }
}
