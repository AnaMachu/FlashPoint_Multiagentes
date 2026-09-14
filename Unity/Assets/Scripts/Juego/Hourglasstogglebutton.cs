using System.Collections;
using UnityEngine;

public class HourglassToggleButton : MonoBehaviour
{

    public SimulationManager simulationManager;
    public RectTransform hourglassTransform;

    // Cuánto tarda en girar
    public float rotationDuration = 0.25f;

    // Ángulos
    private const float AnguloVertical = 0f;
    private const float AnguloHorizontal = 90f;

    private Coroutine rotacionEnCurso;

    public void OnClickToggle()
    {
        if (simulationManager.isPlaying)
        {
            Pause();
        }
        else
        {
            Resume();
        }
    }

    // Detiene la simulación y muestra el reloj en posición de pausa.
    public void Pause()
    {
        if (!simulationManager.isPlaying)
        {
            return;
        }

        simulationManager.OnClickStopAutoPlay();
        GirarHacia(AnguloHorizontal);
    }

    // Reanuda la simulación y muestra el reloj en posición vertical.
    public void Resume()
    {
        if (simulationManager.isPlaying)
        {
            return;
        }

        simulationManager.OnClickStartAutoPlay();
        GirarHacia(AnguloVertical);
    }

    private void GirarHacia(float anguloDestino)
    {
        if (rotacionEnCurso != null)
        {
            StopCoroutine(rotacionEnCurso);
        }

        rotacionEnCurso = StartCoroutine(RotarSuave(anguloDestino));
    }

    private IEnumerator RotarSuave(float anguloDestino)
    {
        float anguloInicial = hourglassTransform.localEulerAngles.z;
        float elapsed = 0f;

        while (elapsed < rotationDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float anguloActual = Mathf.LerpAngle(
                anguloInicial,
                anguloDestino,
                elapsed / rotationDuration
            );

            hourglassTransform.localEulerAngles = new Vector3(0f, 0f, anguloActual);
            yield return null;
        }

        hourglassTransform.localEulerAngles = new Vector3(0f, 0f, anguloDestino);
        rotacionEnCurso = null;
    }
}
