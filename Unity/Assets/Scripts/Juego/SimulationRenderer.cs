using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class SimulationRenderer : MonoBehaviour
{
    // Prefabs que se van a mostrar en el tablero
    public GameObject doctor;
    public GameObject ratSwarm;
    public GameObject ratKing;
    public GameObject poi;
    public GameObject[] patientPrefabs;

    // Convierte las coordenadas de Mesa a Unity
    public BoardPositionConverter positionConverter;

    // Conexión con Python
    public SimulationConnection connection;

    // Duración visual de cada evento doctor_moved que llega del servidor.
    public float doctorMoveDuration = 0.35f;

    // Tiempo mínimo para que la card muestre los AP después de cada acción.
    public float actionPointDisplayDuration = 0.15f;

    // Pausa entre cambios visibles que ocurren durante la fase de ambiente.
    public float environmentEventDisplayDuration = 1.2f;

    // Aquí guardamos los objetos que ya existen en Unity.
    // El número es el ID que manda Mesa.
    private Dictionary<int, GameObject> doctors = new Dictionary<int, GameObject>();
    private Dictionary<int, GameObject> ratSwarms = new Dictionary<int, GameObject>();
    private Dictionary<int, GameObject> ratKings = new Dictionary<int, GameObject>();
    private Dictionary<int, GameObject> pois = new Dictionary<int, GameObject>();
    private Dictionary<int, GameObject> patients = new Dictionary<int, GameObject>();


    // Actualiza Unity para que coincida con el estado de Mesa
    public void RenderState()
    {
        if (connection.currentResponse == null)
        {
            Debug.LogError("No hay respuesta de la simulación.");
            return;
        }

        if (connection.currentResponse.state == null)
        {
            Debug.LogError("No hay estado para mostrar.");
            return;
        }

        RenderState(connection.currentResponse.state);
    }

    // Reproduce los movimientos antes de aplicar el estado final del servidor.
    public IEnumerator RenderResponse(
        SimulationResponse response,
        ActiveDoctorCardController activeDoctorCard
    )
    {
        if (response == null || response.state == null)
        {
            yield break;
        }

        int doctorTurnId = GetDoctorTurnId(response.events);

        if (doctorTurnId >= 0 &&
            connection != null &&
            connection.cameraTurnFocus != null)
        {
            connection.cameraTurnFocus.BeginDoctorTurn(doctorTurnId);
        }

        ShowDoctorTurnCircle(doctorTurnId);

        bool inEnvironmentPhase = false;

        if (response.events != null)
        {
            for (int i = 0; i < response.events.Length; i++)
            {
                SimulationEvent simulationEvent = response.events[i];

                if (simulationEvent.type == "environment_started")
                {
                    inEnvironmentPhase = true;
                }

                ApplyVisualEvent(simulationEvent);

                if (inEnvironmentPhase &&
                    IsInfestationEvent(simulationEvent))
                {
                    FocusOnEnvironmentInfestation(simulationEvent);
                }

                if (simulationEvent.type == "patient_picked_up")
                {
                    SetDoctorCarryingParticles(doctorTurnId, true);
                }

                if (simulationEvent.type == "patient_rescued" ||
                    simulationEvent.type == "patient_dropped")
                {
                    SetDoctorCarryingParticles(doctorTurnId, false);
                }

                if (simulationEvent.type == "doctor_moved" ||
                    simulationEvent.type == "doctor_knocked_down")
                {
                    GameObject doctorObject;

                    if (doctors.TryGetValue(simulationEvent.id, out doctorObject))
                    {
                        yield return StartCoroutine(MoveDoctor(
                            doctorObject,
                            simulationEvent.to_x,
                            simulationEvent.to_y
                        ));
                    }
                }

                if (activeDoctorCard != null)
                {
                    activeDoctorCard.UpdateFromEvent(simulationEvent);
                }

                if (simulationEvent.type == "doctor_action_completed" &&
                    actionPointDisplayDuration > 0f)
                {
                    yield return new WaitForSeconds(actionPointDisplayDuration);
                }

                if (inEnvironmentPhase &&
                    IsVisualEnvironmentEvent(simulationEvent) &&
                    environmentEventDisplayDuration > 0f)
                {
                    yield return new WaitForSeconds(
                        environmentEventDisplayDuration
                    );
                }

                if (simulationEvent.type == "environment_ended")
                {
                    inEnvironmentPhase = false;

                    if (connection != null &&
                        connection.cameraTurnFocus != null)
                    {
                        connection.cameraTurnFocus.EndEnvironmentFocus();
                    }
                }
            }
        }

        RenderState(response.state);

        if (doctorTurnId >= 0 &&
            connection != null &&
            connection.cameraTurnFocus != null)
        {
            connection.cameraTurnFocus.EndDoctorTurn();
        }

        ShowDoctorTurnCircle(-1);

        if (connection != null && connection.cameraTurnFocus != null)
        {
            connection.cameraTurnFocus.EndEnvironmentFocus();
        }
    }

    // Aplica los cambios instantáneos antes de reproducir el siguiente evento.
    private void ApplyVisualEvent(SimulationEvent simulationEvent)
    {
        switch (simulationEvent.type)
        {
            case "door_opened":
            case "door_closed":
            case "door_destroyed":
                UpdateDoorByCells(
                    simulationEvent.ax, simulationEvent.ay,
                    simulationEvent.bx, simulationEvent.by,
                    simulationEvent.open, simulationEvent.destroyed
                );
                break;

            case "wall_damaged":
            case "wall_destroyed":
                UpdateWallByCells(
                    simulationEvent.ax, simulationEvent.ay,
                    simulationEvent.bx, simulationEvent.by,
                    simulationEvent.damage, simulationEvent.destroyed
                );
                break;

            case "rat_swarm_created":
                AddOrMoveEntity(ratSwarms, ratSwarm, "RatSwarm", simulationEvent.id, simulationEvent.x, simulationEvent.y);
                break;
            case "rat_swarm_removed":
                RemoveEntity(ratSwarms, simulationEvent.id);
                break;
            case "rat_king_created":
                AddOrMoveEntity(ratKings, ratKing, "RatKing", simulationEvent.id, simulationEvent.x, simulationEvent.y);
                break;
            case "rat_king_removed":
                RemoveEntity(ratKings, simulationEvent.id);
                break;
            case "rat_king_demoted":
                RemoveEntity(ratKings, simulationEvent.rat_king_id);
                AddOrMoveEntity(ratSwarms, ratSwarm, "RatSwarm", simulationEvent.rat_swarm_id, simulationEvent.x, simulationEvent.y);
                break;
            case "rat_swarm_promoted":
                RemoveEntity(ratSwarms, simulationEvent.rat_swarm_id);
                AddOrMoveEntity(ratKings, ratKing, "RatKing", simulationEvent.rat_king_id, simulationEvent.x, simulationEvent.y);
                break;

            case "poi_created":
                AddOrMoveEntity(pois, poi, "POI", simulationEvent.id, simulationEvent.x, simulationEvent.y);
                break;
            case "poi_destroyed":
                RemoveEntity(pois, simulationEvent.id);
                break;
            case "poi_revealed":
                RemoveEntity(pois, simulationEvent.poi_id);
                break;

            case "patient_created":
            case "patient_dropped":
                AddOrMovePatient(simulationEvent.id, simulationEvent.x, simulationEvent.y);
                break;
            case "patient_picked_up":
            case "patient_rescued":
            case "patient_killed":
                RemoveEntity(patients, simulationEvent.id);
                break;
        }
    }

    private bool IsVisualEnvironmentEvent(SimulationEvent simulationEvent)
    {
        switch (simulationEvent.type)
        {
            case "door_destroyed":
            case "wall_damaged":
            case "wall_destroyed":
            case "rat_swarm_created":
            case "rat_swarm_removed":
            case "rat_king_created":
            case "rat_king_removed":
            case "rat_king_demoted":
            case "rat_swarm_promoted":
            case "poi_created":
            case "poi_destroyed":
            case "poi_revealed":
            case "patient_created":
            case "patient_killed":
            case "patient_rescued":
                return true;
            default:
                return false;
        }
    }

    private bool IsInfestationEvent(SimulationEvent simulationEvent)
    {
        switch (simulationEvent.type)
        {
            case "rat_swarm_created":
            case "rat_swarm_removed":
            case "rat_king_created":
            case "rat_king_removed":
            case "rat_king_demoted":
            case "rat_swarm_promoted":
                return true;
            default:
                return false;
        }
    }

    private void FocusOnEnvironmentInfestation(
        SimulationEvent simulationEvent
    )
    {
        if (connection == null ||
            connection.cameraTurnFocus == null ||
            positionConverter == null)
        {
            return;
        }

        Vector3 infestationPosition = positionConverter.ConvertToUnityPosition(
            simulationEvent.x,
            simulationEvent.y
        );

        connection.cameraTurnFocus.BeginEnvironmentFocus(
            infestationPosition
        );
    }

    private void AddOrMoveEntity(
        Dictionary<int, GameObject> entities,
        GameObject prefab,
        string objectName,
        int id,
        int x,
        int y
    )
    {
        if (prefab == null)
        {
            Debug.LogWarning("No hay prefab para " + objectName + ".");
            return;
        }

        Vector3 position = positionConverter.ConvertToUnityPosition(x, y);
        GameObject entity;

        if (!entities.TryGetValue(id, out entity))
        {
            entity = Instantiate(prefab, position, Quaternion.identity);
            entity.name = objectName + "_" + id;
            entities.Add(id, entity);
            return;
        }

        entity.transform.position = position;
    }

    private void AddOrMovePatient(int id, int x, int y)
    {
        if (patientPrefabs == null || patientPrefabs.Length == 0)
        {
            Debug.LogWarning("No hay prefab para Patient.");
            return;
        }

        GameObject patientPrefab = patientPrefabs[Random.Range(0, patientPrefabs.Length)];
        if (patientPrefab == null)
        {
            Debug.LogWarning("Hay un prefab vacío en Patient Prefabs.");
            return;
        }

        AddOrMoveEntity(patients, patientPrefab, "Patient", id, x, y);
    }

    private void RemoveEntity(Dictionary<int, GameObject> entities, int id)
    {
        GameObject entity;
        if (entities.TryGetValue(id, out entity))
        {
            Destroy(entity);
            entities.Remove(id);
        }
    }

    private void SetDoctorCarryingParticles(int doctorId, bool active)
    {
        if (!doctors.TryGetValue(doctorId, out GameObject doctorObject))
        {
            return;
        }

        ParticleSystem particles = doctorObject.transform.Find("CarryingPatientParticles").GetComponent<ParticleSystem>();

        if (active) particles.Play();
        else particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    private void UpdateDoorByCells(
        int ax,
        int ay,
        int bx,
        int by,
        bool open,
        bool destroyed
    )
    {
        GameObject doorsObject = GameObject.Find("Door");
        if (doorsObject == null)
        {
            Debug.LogWarning("No se encontró el objeto Door.");
            return;
        }

        Door[] doors = doorsObject.GetComponentsInChildren<Door>(true);
        for (int i = 0; i < doors.Length; i++)
        {
            bool mismasCoordenadas =
                (doors[i].ax == ax && doors[i].ay == ay && doors[i].bx == bx && doors[i].by == by)
                ||
                (doors[i].ax == bx && doors[i].ay == by && doors[i].bx == ax && doors[i].by == ay);

            if (mismasCoordenadas)
            {
                doors[i].UpdateDoor(open, destroyed);
                return;
            }
        }

        Debug.LogWarning("No se encontró la puerta del evento.");
    }

    private void UpdateWallByCells(
        int ax,
        int ay,
        int bx,
        int by,
        int damage,
        bool destroyed
    )
    {
        GameObject wallsObject = GameObject.Find("Walls");
        if (wallsObject == null)
        {
            Debug.LogWarning("No se encontró el objeto Walls.");
            return;
        }

        Wall[] walls = wallsObject.GetComponentsInChildren<Wall>(true);
        for (int i = 0; i < walls.Length; i++)
        {
            bool mismasCoordenadas =
                (walls[i].ax == ax && walls[i].ay == ay && walls[i].bx == bx && walls[i].by == by)
                ||
                (walls[i].ax == bx && walls[i].ay == by && walls[i].bx == ax && walls[i].by == ay);

            if (mismasCoordenadas)
            {
                walls[i].UpdateWall(damage, destroyed);
                return;
            }
        }

        Debug.LogWarning("No se encontró el muro del evento.");
    }

    private void ShowDoctorTurnCircle(int activeDoctorId)
    {
        foreach (KeyValuePair<int, GameObject> doctorEntry in doctors)
        {
            SetDoctorCircleActive(
                doctorEntry.Value,
                doctorEntry.Key == activeDoctorId
            );
        }
    }

    
    public static void SetDoctorCircleActive(
        GameObject doctorObject,
        bool isActive
    )
    {
        if (doctorObject == null)
        {
            return;
        }

        Transform[] children =
            doctorObject.GetComponentsInChildren<Transform>(true);

        for (int i = 0; i < children.Length; i++)
        {
            if (children[i].name == "DoctorCircle")
            {
                children[i].gameObject.SetActive(isActive);
                return;
            }
        }
    }

    private int GetDoctorTurnId(SimulationEvent[] events)
    {
        if (events == null)
        {
            return -1;
        }

        for (int i = 0; i < events.Length; i++)
        {
            if (events[i].type == "doctor_turn_started")
            {
                return events[i].id;
            }
        }

        return -1;
    }

    void RenderState(SimulationState state)
    {

        RenderDoctors(state.doctors);
        RenderRatSwarms(state.rat_swarms);
        RenderRatKings(state.rat_kings);
        RenderPois(state.pois);
        RenderPatients(state.patients);

        RenderWalls(state.walls); 
        RenderDoors(state.doors);
    }

    IEnumerator MoveDoctor(GameObject doctorObject, int x, int y)
    {
        Animator animator = doctorObject.GetComponentInChildren<Animator>();

        Vector3 initialPosition = doctorObject.transform.position;
        Vector3 finalPosition = positionConverter.ConvertToUnityPosition(x, y);

        // Calculate movement direction before moving
        Vector3 direction = finalPosition - initialPosition;
        direction.y = 0f;

        // Face the movement direction before starting
        if (direction.sqrMagnitude > 0.001f)
        {
            doctorObject.transform.rotation = Quaternion.LookRotation(direction);
        }

        if (doctorMoveDuration <= 0f)
        {
            doctorObject.transform.position = finalPosition;
            yield break;
        }

        // empieza la animación de caminar al moverse
        animator.SetBool("IsWalking", true);
        animator.Play("Base Layer.Armature|Walk_Formal_Loop", 0, 0f);


        float elapsed = 0f;

        while (elapsed < doctorMoveDuration)
        {
            elapsed += Time.deltaTime;

            float t = Mathf.Clamp01(elapsed / doctorMoveDuration);

            doctorObject.transform.position = Vector3.Lerp(
                initialPosition,
                finalPosition,
                t
            );

            yield return null;
        }

        doctorObject.transform.position = finalPosition;

        animator.SetBool("IsWalking", false);
    }


    void RenderDoctors(DoctorData[] datos)
    {
        List<int> idsActuales = new List<int>();

        if (datos != null)
        {
            for (int i = 0; i < datos.Length; i++)
            {
                int id = datos[i].id;
                idsActuales.Add(id);

                Vector3 posicion =
                    positionConverter.ConvertToUnityPosition(
                        datos[i].x,
                        datos[i].y
                    );

                // Si todavía no existe, lo creamos
                if (!doctors.ContainsKey(id))
                {
                    GameObject nuevoDoctor =
                        Instantiate(
                            doctor,
                            posicion,
                            Quaternion.identity
                        );

                    nuevoDoctor.name = "Doctor_" + id;

                    doctors.Add(id, nuevoDoctor);
                }
                else
                {
                    // actualiza posicion
                    doctors[id].transform.position = posicion;
                }
            }
        }

        RemoveMissingDoctors(idsActuales);
    }


    void RenderRatSwarms(EntityData[] datos)
    {
        List<int> idsActuales = new List<int>();

        if (datos != null)
        {
            for (int i = 0; i < datos.Length; i++)
            {
                int id = datos[i].id;
                idsActuales.Add(id);

                Vector3 posicion =
                    positionConverter.ConvertToUnityPosition(
                        datos[i].x,
                        datos[i].y
                    );

                if (!ratSwarms.ContainsKey(id))
                {
                    GameObject nuevo =
                        Instantiate(
                            ratSwarm,
                            posicion,
                            Quaternion.identity
                        );

                    nuevo.name = "RatSwarm_" + id;

                    ratSwarms.Add(id, nuevo);
                }
                else
                {
                    ratSwarms[id].transform.position = posicion;
                }
            }
        }

        RemoveMissingRatSwarms(idsActuales);
    }


    void RenderRatKings(EntityData[] datos)
    {
        List<int> idsActuales = new List<int>();

        if (datos != null)
        {
            for (int i = 0; i < datos.Length; i++)
            {
                int id = datos[i].id;
                idsActuales.Add(id);

                Vector3 posicion =
                    positionConverter.ConvertToUnityPosition(
                        datos[i].x,
                        datos[i].y
                    );

                if (!ratKings.ContainsKey(id))
                {
                    GameObject nuevo =
                        Instantiate(
                            ratKing,
                            posicion,
                            Quaternion.identity
                        );

                    nuevo.name = "RatKing_" + id;

                    ratKings.Add(id, nuevo);
                }
                else
                {
                    ratKings[id].transform.position = posicion;
                }
            }
        }

        RemoveMissingRatKings(idsActuales);
    }


    void RenderPois(EntityData[] datos)
    {
        List<int> idsActuales = new List<int>();

        if (datos != null)
        {
            for (int i = 0; i < datos.Length; i++)
            {
                int id = datos[i].id;
                idsActuales.Add(id);

                Vector3 posicion =
                    positionConverter.ConvertToUnityPosition(
                        datos[i].x,
                        datos[i].y
                    );

                if (!pois.ContainsKey(id))
                {
                    GameObject nuevo =
                        Instantiate(
                            poi,
                            posicion,
                            Quaternion.identity
                        );

                    nuevo.name = "POI_" + id;

                    pois.Add(id, nuevo);
                }
                else
                {
                    pois[id].transform.position = posicion;
                }
            }
        }

        RemoveMissingPois(idsActuales);
    }


    void RenderPatients(EntityData[] datos)
    {
        List<int> idsActuales = new List<int>();

        if (datos != null)
        {
            for (int i = 0; i < datos.Length; i++)
            {
                int id = datos[i].id;
                idsActuales.Add(id);

                Vector3 posicion =
                    positionConverter.ConvertToUnityPosition(
                        datos[i].x,
                        datos[i].y
                    );

                if (!patients.ContainsKey(id))
                {
                    if (patientPrefabs == null || patientPrefabs.Length == 0)
                    {
                        Debug.LogError("Asigna al menos un prefab en Patient Prefabs.");
                        continue;
                    }

                    GameObject patientPrefab = patientPrefabs[
                        Random.Range(0, patientPrefabs.Length)
                    ];

                    if (patientPrefab == null)
                    {
                        Debug.LogError("Hay un prefab vacío en Patient Prefabs.");
                        continue;
                    }

                    GameObject nuevo =
                        Instantiate(
                            patientPrefab,
                            posicion,
                            Quaternion.identity
                        );

                    nuevo.name = "Patient_" + id;

                    patients.Add(id, nuevo);
                }
                else
                {
                    patients[id].transform.position = posicion;
                }
            }
        }

        RemoveMissingPatients(idsActuales);
    }

    void RenderWalls(WallData[] datos)
    {
        if (datos == null)
        {
            return;
        }

        GameObject wallsObject = GameObject.Find("Walls");

        if (wallsObject == null)
        {
            Debug.LogError("No se encontró el objeto Walls.");
            return;
        }

        Wall[] walls = wallsObject.GetComponentsInChildren<Wall>(true);

        for (int i = 0; i < datos.Length; i++)
        {
            for (int j = 0; j < walls.Length; j++)
            {
                bool mismasCoordenadas =
                    (walls[j].ax == datos[i].ax &&
                    walls[j].ay == datos[i].ay &&
                    walls[j].bx == datos[i].bx &&
                    walls[j].by == datos[i].by)
                    ||
                    (walls[j].ax == datos[i].bx &&
                    walls[j].ay == datos[i].by &&
                    walls[j].bx == datos[i].ax &&
                    walls[j].by == datos[i].ay);

                if (mismasCoordenadas)
                {
                    walls[j].UpdateWall(
                        datos[i].damage,
                        datos[i].destroyed
                    );
                }
            }
        }
    }

    void RenderDoors(DoorData[] datos)
    {
        if (datos == null)
        {
            return;
        }

        GameObject doorsObject = GameObject.Find("Door");

        if (doorsObject == null)
        {
            Debug.LogError("No se encontró el objeto Door.");
            return;
        }

        Door[] doors = doorsObject.GetComponentsInChildren<Door>(true);

        for (int i = 0; i < datos.Length; i++)
        {
            for (int j = 0; j < doors.Length; j++)
            {
                bool mismasCoordenadas =
                    (doors[j].ax == datos[i].ax &&
                    doors[j].ay == datos[i].ay &&
                    doors[j].bx == datos[i].bx &&
                    doors[j].by == datos[i].by)
                    ||
                    (doors[j].ax == datos[i].bx &&
                    doors[j].ay == datos[i].by &&
                    doors[j].bx == datos[i].ax &&
                    doors[j].by == datos[i].ay);

                if (mismasCoordenadas)
                {
                    doors[j].UpdateDoor(
                        datos[i].open,
                        datos[i].destroyed
                    );

                    break;
                }
            }
        }
    }

    void RemoveMissingDoctors(List<int> idsActuales)
    {
        List<int> borrar = new List<int>();

        foreach (int id in doctors.Keys)
        {
            if (!idsActuales.Contains(id))
            {
                borrar.Add(id);
            }
        }

        for (int i = 0; i < borrar.Count; i++)
        {
            Destroy(doctors[borrar[i]]);
            doctors.Remove(borrar[i]);
        }
    }


    void RemoveMissingRatSwarms(List<int> idsActuales)
    {
        List<int> borrar = new List<int>();

        foreach (int id in ratSwarms.Keys)
        {
            if (!idsActuales.Contains(id))
            {
                borrar.Add(id);
            }
        }

        for (int i = 0; i < borrar.Count; i++)
        {
            Destroy(ratSwarms[borrar[i]]);
            ratSwarms.Remove(borrar[i]);
        }
    }


    void RemoveMissingRatKings(List<int> idsActuales)
    {
        List<int> borrar = new List<int>();

        foreach (int id in ratKings.Keys)
        {
            if (!idsActuales.Contains(id))
            {
                borrar.Add(id);
            }
        }

        for (int i = 0; i < borrar.Count; i++)
        {
            Destroy(ratKings[borrar[i]]);
            ratKings.Remove(borrar[i]);
        }
    }


    void RemoveMissingPois(List<int> idsActuales)
    {
        List<int> borrar = new List<int>();

        foreach (int id in pois.Keys)
        {
            if (!idsActuales.Contains(id))
            {
                borrar.Add(id);
            }
        }

        for (int i = 0; i < borrar.Count; i++)
        {
            Destroy(pois[borrar[i]]);
            pois.Remove(borrar[i]);
        }
    }


    void RemoveMissingPatients(List<int> idsActuales)
    {
        List<int> borrar = new List<int>();

        foreach (int id in patients.Keys)
        {
            if (!idsActuales.Contains(id))
            {
                borrar.Add(id);
            }
        }

        for (int i = 0; i < borrar.Count; i++)
        {
            Destroy(patients[borrar[i]]);
            patients.Remove(borrar[i]);
        }
    }
}
