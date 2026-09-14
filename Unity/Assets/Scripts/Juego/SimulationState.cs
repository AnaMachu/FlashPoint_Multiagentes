using System;

// Guarda la información básica de los doctores
[Serializable]
public class DoctorData
{
    public int id;

    // Posición del doctor dentro del tablero
    public int x;
    public int y;

    // Puntos de acción disponibles
    public int action_points;

    // -1 significa que no está cargando ningún paciente
    public int carried_patient_id;
}


// Esta clase sirve para las entidades que solo necesitan ID y posición.
[Serializable]
public class EntityData
{
    public int id;
    public int x;
    public int y;
}


// Información de cada muro del tablero
[Serializable]
public class WallData
{
    public int id;

    // Las dos casillas que divide el muro
    public int ax;
    public int ay;
    public int bx;
    public int by;

    // Cuánto daño ha recibido
    public int damage;

    // Indica si el muro ya fue destruido
    public bool destroyed;
}


// Información de cada puerta
[Serializable]
public class DoorData
{
    public int id;

    // Las dos casillas que conecta la puerta
    public int ax;
    public int ay;
    public int bx;
    public int by;

    // Estado actual de la puerta
    public bool open;
    public bool destroyed;
}


// Representa una acción que ocurrió durante la simulación
// Los campos que no se usen simplemente llegan con su valor por defecto.
[Serializable]
public class SimulationEvent
{
    
    public int sequence;
    public string type;

    // ID de la entidad relacionada con el evento
    public int id;

    public int doctor_id;

    public int other_id;
    public int poi_id;
    public int rat_swarm_id;
    public int rat_king_id;

    // Posición sencilla, usada por eventos como outbreak_started
    public int x;
    public int y;

    // Posición inicial y final para movimientos o propagaciones
    public int from_x;
    public int from_y;
    public int to_x;
    public int to_y;

    // Coordenadas de muros o puertas si algún evento las necesita
    public int ax;
    public int ay;
    public int bx;
    public int by;

    // Datos adicionales que pueden cambiar durante un evento
    public int action_points;
    public int action_points_after;
    public int damage;
    public bool open;
    public bool destroyed;
}


// Este es el estado completo del juego después de que ocurrieron los eventos
[Serializable]
public class SimulationState
{
    
    public int width;
    public int height;

    // Información del turno actual
    public int turn;
    public string phase;
    public int active_doctor_id;

    // running, victory o defeat
    public string game_status;
    public int house_damage;
    public int patients_rescued;
    public int patients_killed;

    // Estrategia que está utilizando la simulación
    public string strategy;

    public DoctorData[] doctors;

    public EntityData[] rat_swarms;
    public EntityData[] rat_kings;
    public EntityData[] pois;
    public EntityData[] patients;

    public WallData[] walls;
    public DoorData[] doors;
}


// Esta clase sirve como molde para guardar todo el JSON que manda Python

[Serializable]
public class SimulationResponse
{
    public string api_version;

    // Cambia cada vez que la simulación avanza
    public int state_version;

    public SimulationEvent[] events;

    public SimulationState state;
}
