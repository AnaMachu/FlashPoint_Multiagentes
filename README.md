# FlashPoint_Multiagentes
## Plague Point - Multiagentes

## Diagramas de estado

Los diagramas de estado requeridos para la entrega se encuentran en la carpeta [`diagramas de estado`](./diagramas%20de%20estado/). Los comportamientos marcados como **propuestos** representan la siguiente etapa del proyecto; no están implementados todavía en `PlagueDoctorAgent.step()`.

- [Estado del juego](./diagramas%20de%20estado/01-juego.md)
- [Estado del agente](./diagramas%20de%20estado/02-agente.md)
- [Estado del tablero](./diagramas%20de%20estado/03-tablero.md)
- [Estados de POI y pacientes](./diagramas%20de%20estado/04-poi-y-pacientes.md)
- [Estados de la infestación](./diagramas%20de%20estado/05-infestacion.md)
- [Estados de puertas y muros](./diagramas%20de%20estado/06-puertas-y-muros.md)
- [Acciones y estados del médico de la peste](./diagramas%20de%20estado/07-acciones-del-medico.md)


### File structure

```
FlashPoint_Multiagentes/
├── server.py              # HTTP bridge between Unity and the simulation
├── requirements.txt       # Python dependencies
├── plague_sim/
│   ├── __init__.py
│   ├── model.py           # board, rules, turns, infestation and game state
│   ├── agents.py          # PlagueDoctorAgent behaviour and decisions
│   └── entities.py        # patients, encounters, walls, doors and rats
└── LICENSE
```

La suite de pruebas vive en `tests/` y cubre las reglas básicas, las fases y
los endpoints HTTP.

## API v1

Inicia el servidor con `python server.py` en el puerto `8585`. Las respuestas
de simulación tienen esta forma:

```json
{
  "api_version": "v1",
  "state_version": 0,
  "events": [],
  "state": {}
}
```

Endpoints disponibles:

- `GET /state`: devuelve el snapshot actual. Si aún no existe un modelo, crea
  el estado inicial.
- `POST /reset`: reinicia el modelo. Acepta `strategy`, `num_agents` y `seed`.
- `POST /step_doctor`: ejecuta el turno completo del Doctor activo y devuelve
  sus eventos ordenados en una sola respuesta.
- `POST /step_environment`: ejecuta toda la fase ambiental.
- `POST /step_complete_turn`: termina las acciones restantes del Doctor y
  ejecuta la fase ambiental.
- `POST /step`: alias de `/step_complete_turn`.

`state.phase` puede ser `doctor`, `environment` o `finished`. El campo
`turn` cuenta únicamente turnos completos terminados. Unity debe reproducir
`events` por `sequence` y usar `state` como snapshot final. `state_version`
se reinicia en 0, aumenta una vez por cada fase ejecutada y no cambia al usar
`GET /state`. Los campos de entidad se exportan con coordenadas planas `x`,
`y`; cuando un médico no carga paciente, `carried_patient_id` vale `-1`.

## Simulación sin Unity

La estrategia `random` selecciona una acción legal al azar y juega una acción
por llamada interna. Para ejecutar una partida completa y ver sus datos:

```text
python run_simulation.py --strategy random --num-agents 2 --seed 7 --max-turns 500
```

El resultado JSON indica la causa de fin (`rescued_7`, `patients_killed_4` o
`collapse`), turnos iniciados, rescates, muertes contabilizadas antes del fin,
daño estructural y `truncated` cuando se alcanza el límite sin terminar.

Assets de terceros:
- Universal Animation Library / Universal Animation Library 2 by Quaternius
  (https://quaternius.com) — licensed under CC BY 4.0
  (http://creativecommons.org/licenses/by/4.0/)
- Free Medieval 3D People Low Poly Pack
  (https://free-game-assets.itch.io/free-medieval-3d-people-low-poly-pack)
- "Rat" 3D model via Sketchfab
  (https://sketchfab.com/3d-models/rat-801d26d47ebf41baa17055287a82da08)
- "Rat" 3D model via Sketchfab
  (https://sketchfab.com/3d-models/rat-c4672c293e53434ea5659ddf8fee8ee8)
- "The Plague Doctor" 3D model via Sketchfab — licensed under CC BY 4.0
  (https://sketchfab.com/3d-models/the-plague-doctor-73ea574f446f49ba8018bdea64d59952)
- "Dusty Piano" 3D model via Sketchfab
  (https://sketchfab.com/3d-models/dusty-piano-fe58e81e5fa940319e79796e23053182)

