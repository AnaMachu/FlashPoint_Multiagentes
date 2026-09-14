# Modelo principal de la simulación PlaguePoint.

from mesa import Model
from mesa.datacollection import DataCollector
from mesa.space import MultiGrid

from .agents import PlagueDoctorAgent
from .entities import Door, POI, Patient, RatKing, RatSwarm, Wall

def model_result(model):
    # Devuelve una etiqueta simple de resultado para DataCollector y batch_run.
    if not model.game_over:
        return "running"
    return "victory" if model.game_won else "defeat"


def patients_on_board(model):
    return sum(isinstance(entity, Patient) and entity.pos is not None for entity in model.agents)


def patients_carried(model):
    return sum(doctor.carried_patient is not None for doctor in model.doctors)


def patients_hidden(model):
    return sum(isinstance(entity, POI) and entity.has_patient for entity in model.agents)


def patients_in_pool(model):
    return sum(model.poi_pool)


class PlagueSimulationModel(Model):
    # Almacena el tablero, las entidades y las reglas globales del juego.

    BOARD_WIDTH = 10
    BOARD_HEIGHT = 8

    MAX_HOUSE_DAMAGE = 24
    PATIENTS_TO_RESCUE = 7
    MAX_PATIENTS_KILLED = 4

    TOTAL_PATIENTS = 10
    TOTAL_EMPTY_POIS = 5
    ACTIVE_POIS_TARGET = 3

    DIRECTIONS = (
        (1, 0),
        (-1, 0),
        (0, 1),
        (0, -1),
    )

    # Posiciones iniciales fijas del modo familiar para este tablero.
    INITIAL_RAT_KING_POSITIONS = (
        (2, 3), (2, 2), (3, 3), (3, 2), (4, 4),
        (4, 3), (5, 3), (6, 6), (6, 5), (7, 5),
    )

    INITIAL_POI_POSITIONS = (
        (1, 5),
        (8, 5),
        (4, 2),
    )

    EXTERIOR_DOORS = (
        ((0, 3), (1, 3)),
        ((3, 6), (3, 7)),
        ((8, 4), (9, 4)),
        ((6, 0), (6, 1)),
    )

    EXTERIOR_ENTRANCES = ((0, 3), (3, 7), (9, 4), (6, 0))

    INTERIOR_DOORS = (
        ((5, 6), (6, 6)),
        ((7, 6), (8, 6)),
        ((4, 4), (4, 5)),
        ((6, 4), (7, 4)),
        ((8, 2), (8, 3)),
        ((5, 2), (6, 2)),
        ((3, 1), (4, 1)),
        ((2, 3), (3, 3)),
    )

    def __init__(
        self,
        seed=None,
        strategy="skip",
        num_agents=1,
    ):
        # Mesa 3.5 acepta rng y expone self.random para elecciones reproducibles.
        super().__init__(rng=seed)

        self.width = self.BOARD_WIDTH
        self.height = self.BOARD_HEIGHT
        self.seed = seed
        self.grid = MultiGrid(self.width, self.height, torus=False)

        # Los muros y las puertas están entre celdas, no dentro de MultiGrid.
        self.boundaries = {}
        self.boundary_ids = {}
        self.next_boundary_id = 1

        self.house_damage = 0
        self.turn = 0
        self.doctor_turns_started = 0
        self.running = True
        self.game_over = False
        self.game_won = False
        self.end_reason = None
        self.phase = "doctor"
        self.doctor_turn_started = False
        self.events = []

        self.patients_rescued = 0
        self.patients_killed = 0

        self.doctors = []
        self.active_doctor_index = 0

        self.strategy = strategy
        self.num_agents = num_agents

        self.poi_pool = []

        # DataCollector conserva las variables usadas por batch_run de Mesa.
        # Solo se usan reporteros del modelo para que cada ejecución por lotes
        # produzca una fila por paso de simulación en lugar de una por agente.
        self.datacollector = DataCollector(
            model_reporters={
                "result": model_result,
                "end_reason": "end_reason",
                "turns_completed": "turn",
                "doctor_turns_started": "doctor_turns_started",
                "patients_rescued": "patients_rescued",
                "patients_killed": "patients_killed",
                "house_damage": "house_damage",
                "patients_on_board": patients_on_board,
                "patients_carried": patients_carried,
                "patients_hidden": patients_hidden,
                "patients_in_pool": patients_in_pool,
            }
        )

        self._setup_house()
        self.create_poi_pool()
        self._setup_initial_entities()
        self._setup_initial_doctors()
        self.events = []

        # Guarda el estado inicial como paso 0.
        self.datacollector.collect(self)

    # ==========================================================
    # Límites de la casa
    # ==========================================================

    @staticmethod
    def edge_key(cell_a, cell_b):
        # Devuelve la misma clave de diccionario sin importar el orden de las celdas.
        return tuple(sorted((cell_a, cell_b)))

    def add_wall(self, cell_a, cell_b):
        # Coloca un muro entre dos celdas vecinas.
        key = self.edge_key(cell_a, cell_b)
        self.boundaries[key] = Wall()
        self.boundary_ids.setdefault(key, self.next_boundary_id)
        if self.boundary_ids[key] == self.next_boundary_id:
            self.next_boundary_id += 1

    def add_door(self, cell_a, cell_b, is_open=False):
        # Coloca una puerta y reemplaza el muro del mismo borde si es necesario.
        key = self.edge_key(cell_a, cell_b)
        self.boundaries[key] = Door(is_open)
        self.boundary_ids.setdefault(key, self.next_boundary_id)
        if self.boundary_ids[key] == self.next_boundary_id:
            self.next_boundary_id += 1

    def get_boundary_id(self, cell_a, cell_b):
        # Devuelve el ID persistente de Unity para un muro o una puerta.
        return self.boundary_ids[self.edge_key(cell_a, cell_b)]

    def get_boundary(self, cell_a, cell_b):
        # Devuelve el muro, la puerta o None entre dos celdas.
        return self.boundaries.get(self.edge_key(cell_a, cell_b))

    def are_neighbors(self, cell_a, cell_b):
        # Devuelve True solo para celdas ortogonalmente adyacentes del tablero.
        if not self.is_inside_board(cell_a) or not self.is_inside_board(cell_b):
            return False

        x_distance = abs(cell_a[0] - cell_b[0])
        y_distance = abs(cell_a[1] - cell_b[1])
        return x_distance + y_distance == 1

    def can_cross(self, cell_a, cell_b):
        # Indica si actualmente se puede cruzar un borde adyacente.
        if not self.are_neighbors(cell_a, cell_b):
            return False

        boundary = self.get_boundary(cell_a, cell_b)
        return boundary is None or boundary.is_passable

    def damage_boundary(self, cell_a, cell_b):
        # Daña un muro o una puerta y devuelve el daño estructural añadido.
        boundary = self.get_boundary(cell_a, cell_b)

        if boundary is None:
            return 0

        was_destroyed = boundary.is_destroyed
        damage_added = boundary.take_damage()

        if damage_added and isinstance(boundary, Wall):
            cells = self.edge_key(cell_a, cell_b)
            self.emit_event(
                "wall_damaged",
                id=self.get_boundary_id(cell_a, cell_b),
                ax=cells[0][0], ay=cells[0][1],
                bx=cells[1][0], by=cells[1][1],
                damage=boundary.damage,
                destroyed=boundary.is_destroyed,
            )
            if not was_destroyed and boundary.is_destroyed:
                self.emit_event(
                    "wall_destroyed",
                    id=self.get_boundary_id(cell_a, cell_b),
                    ax=cells[0][0], ay=cells[0][1],
                    bx=cells[1][0], by=cells[1][1],
                    damage=boundary.damage,
                    destroyed=True,
                )
        elif not was_destroyed and boundary.is_destroyed:
            cells = self.edge_key(cell_a, cell_b)
            self.emit_event(
                "door_destroyed",
                id=self.get_boundary_id(cell_a, cell_b),
                ax=cells[0][0], ay=cells[0][1],
                bx=cells[1][0], by=cells[1][1],
                open=boundary.is_open,
                destroyed=True,
            )

        # Solo los muros suman puntos al daño estructural de 24 de la casa.
        if isinstance(boundary, Wall):
            self.house_damage += damage_added
            self.check_game_end()

        return damage_added

    def _setup_house(self):
        """Crea los muros del tablero fijo y después sustituye puertas."""
        # Perímetro de la casa.
        for x in range(1, 9):
            self.add_wall((x, 0), (x, 1))
            self.add_wall((x, 6), (x, 7))

        for y in range(1, 7):
            self.add_wall((0, y), (1, y))
            self.add_wall((8, y), (9, y))

        # Muros que dividen habitaciones.
        wall_segments = (
            ((1, 4), (1, 5)), ((2, 4), (2, 5)),
            ((3, 4), (3, 5)), ((4, 4), (4, 5)),
            ((5, 4), (5, 5)), ((6, 4), (6, 5)),
            ((7, 4), (7, 5)), ((8, 4), (8, 5)),

            ((3, 2), (3, 3)), ((4, 2), (4, 3)),
            ((5, 2), (5, 3)), ((6, 2), (6, 3)),
            ((7, 2), (7, 3)), ((8, 2), (8, 3)),

            ((2, 4), (3, 4)), ((2, 3), (3, 3)),
            ((3, 2), (4, 2)), ((3, 1), (4, 1)),
            ((5, 6), (6, 6)), ((5, 5), (6, 5)),
            ((5, 2), (6, 2)), ((5, 1), (6, 1)),
            ((7, 6), (8, 6)), ((7, 5), (8, 5)),
            ((6, 4), (7, 4)), ((6, 3), (7, 3)),
        )

        for cell_a, cell_b in wall_segments:
            self.add_wall(cell_a, cell_b)

        # Entradas abiertas y puertas interiores cerradas.
        for cell_a, cell_b in self.EXTERIOR_DOORS:
            self.add_door(cell_a, cell_b, is_open=True)

        for cell_a, cell_b in self.INTERIOR_DOORS:
            self.add_door(cell_a, cell_b, is_open=False)

    # ==========================================================
    # Consultas del tablero y de las celdas
    # ==========================================================

    def is_inside_board(self, position):
        x, y = position
        return 0 <= x < self.width and 0 <= y < self.height

    def is_interior_position(self, position):
        # Devuelve True solo para celdas dentro de la casa.
        x, y = position
        return 1 <= x <= 8 and 1 <= y <= 6

    def is_exterior_position(self, position):
        # Devuelve True para celdas válidas del tablero fuera de la casa.
        return self.is_inside_board(position) and not self.is_interior_position(position)

    def get_neighbors(self, position):
        # Devuelve los vecinos ortogonales que siguen dentro del tablero.
        x, y = position
        possible = (
            (x + 1, y),
            (x - 1, y),
            (x, y + 1),
            (x, y - 1),
        )
        return [cell for cell in possible if self.is_inside_board(cell)]

    def get_entity(self, position, entity_type):
        # Devuelve la primera entidad coincidente de una celda o None.
        return next((entity for entity in self.grid.get_cell_list_contents([position]) if isinstance(entity, entity_type)), None)

    def random_interior_position(self):
        # Equivale a lanzar las coordenadas de un tablero de 8 por 6.
        return (
            self.random.randrange(1, 9),
            self.random.randrange(1, 7),
        )

    # ==========================================================
    # Configuración fija del juego
    # ==========================================================

    def _setup_initial_entities(self):
        # Coloca los RatKings y POI iniciales fijos.
        for position in self.INITIAL_RAT_KING_POSITIONS:
            self.create_rat_king(position)

        # Las posiciones de los POI son fijas, pero su contenido oculto se mezcla.
        for position in self.INITIAL_POI_POSITIONS:
            self.create_poi(position, self.poi_pool.pop())

    def _setup_initial_doctors(self):
        # Crea los doctores en las entradas exteriores.
        for i in range(self.num_agents):
            doctor = PlagueDoctorAgent(
                self,
                strategy=self.strategy
            )
            position = self.EXTERIOR_ENTRANCES[i % len(self.EXTERIOR_ENTRANCES)]
            self.grid.place_agent(doctor, position)
            self.doctors.append(doctor)

    # ==========================================================
    # Infestación
    # ==========================================================

    def create_rat_swarm(self, position):
        swarm = RatSwarm(self)
        self.grid.place_agent(swarm, position)
        self.emit_event(
            "rat_swarm_created",
            id=swarm.unique_id,
            x=position[0],
            y=position[1],
        )
        return swarm

    def create_rat_king(self, position):
        rat_king = RatKing(self)
        self.grid.place_agent(rat_king, position)
        self.emit_event(
            "rat_king_created",
            id=rat_king.unique_id,
            x=position[0],
            y=position[1],
        )
        self.resolve_rat_king_cell(position)
        return rat_king

    def remove_infestation(self, infestation, emit_event=True):
        if emit_event and infestation.pos is not None:
            event_type = (
                "rat_swarm_removed"
                if isinstance(infestation, RatSwarm)
                else "rat_king_removed"
            )
            self.emit_event(
                event_type,
                id=infestation.unique_id,
                x=infestation.pos[0],
                y=infestation.pos[1],
            )
        if infestation.pos is not None:
            self.grid.remove_agent(infestation)
        infestation.remove()

    def demote_rat_king(self, rat_king):
        position = rat_king.pos
        king_id = rat_king.unique_id

        self.remove_infestation(rat_king, emit_event=False)

        swarm = RatSwarm(self)
        self.grid.place_agent(swarm, position)

        self.emit_event(
            "rat_king_demoted",
            rat_king_id=king_id,
            rat_swarm_id=swarm.unique_id,
            x=position[0],
            y=position[1],
        )

        return swarm

    def promote_rat_swarm(self, swarm):
        # Reemplaza un RatSwarm por un RatKing en la misma celda.
        position = swarm.pos
        swarm_id = swarm.unique_id
        self.remove_infestation(swarm, emit_event=False)
        rat_king = RatKing(self)
        self.grid.place_agent(rat_king, position)
        self.emit_event(
            "rat_swarm_promoted",
            rat_swarm_id=swarm_id,
            rat_king_id=rat_king.unique_id,
            x=position[0],
            y=position[1],
        )
        self.resolve_rat_king_cell(position)
        return rat_king

    def add_infestation(self, position):
        # Aplica Vacía -> Enjambre -> Rey -> Brote.
        infestation = self.get_entity(position, (RatSwarm, RatKing))

        if infestation is None:
            return self.create_rat_swarm(position)

        if isinstance(infestation, RatSwarm):
            return self.promote_rat_swarm(infestation)

        self.trigger_rat_king_outbreak(position)
        return infestation

    def spawn_round_infestation(self):
        # Avanza la infestación una vez en una coordenada interior aleatoria.
        position = self.random_interior_position()
        return position, self.add_infestation(position)

    def trigger_rat_king_outbreak(self, position):
        # Inicia un brote en cuatro direcciones desde el RatKing original.
        self.emit_event("outbreak_started", x=position[0], y=position[1])
        for direction in self.DIRECTIONS:
            if self.game_over:
                return
            self.spread_outbreak(position, direction)

    def spread_outbreak(self, position, direction):
        # Propaga una ola de brote en una dirección hasta que se resuelve.
        current = position

        while True:
            target = (
                current[0] + direction[0],
                current[1] + direction[1],
            )

            if not self.is_inside_board(target):
                return

            if not self.resolve_outbreak_boundary(current, target):
                return

            infestation = self.get_entity(target, (RatSwarm, RatKing))

            # Un brote crea directamente un RatKing en una celda vacía.
            if infestation is None:
                self.create_rat_king(target)
                return

            # Un RatSwarm asciende a RatKing y detiene esta dirección.
            if isinstance(infestation, RatSwarm):
                self.promote_rat_swarm(infestation)
                return

            # Un RatKing continúa la onda expansiva en la misma dirección.
            current = target

    def resolve_outbreak_boundary(self, current, target):
        # Resuelve un impacto contra un muro o una puerta e indica si continúa la ola.
        boundary = self.get_boundary(current, target)

        if boundary is None:
            return True

        if isinstance(boundary, Wall):
            # Un muro destruido antes de esta ola se puede cruzar.
            if boundary.is_destroyed:
                return True

            # Golpear un muro siempre detiene esta ola, aunque el impacto lo destruya.
            self.damage_boundary(current, target)
            return False

        # Una puerta destruida se comporta como un paso abierto.
        if boundary.is_destroyed:
            return True

        # Una puerta abierta se destruye, pero la onda expansiva la atraviesa.
        if boundary.is_open:
            self.damage_boundary(current, target)
            return True

        # Una puerta cerrada se destruye y absorbe esta dirección del brote.
        self.damage_boundary(current, target)
        return False

    def resolve_flashover(self):
        # Asciende los RatSwarm adyacentes a RatKings hasta que no queden cadenas.
        king_positions = [
            entity.pos
            for entity in self.agents
            if isinstance(entity, RatKing) and entity.pos is not None
        ]

        index = 0
        while index < len(king_positions):
            if self.game_over:
                return

            king_position = king_positions[index]
            index += 1

            for neighbor in self.get_neighbors(king_position):
                if not self.can_cross(king_position, neighbor):
                    continue

                infestation = self.get_entity(neighbor, (RatSwarm, RatKing))

                if isinstance(infestation, RatSwarm):
                    new_king = self.promote_rat_swarm(infestation)
                    king_positions.append(new_king.pos)

    def remove_exterior_rat_kings(self):
        # Elimina los RatKings de brotes que terminaron fuera de la casa.
        for entity in list(self.agents):
            if (
                isinstance(entity, RatKing)
                and entity.pos is not None
                and self.is_exterior_position(entity.pos)
            ):
                self.remove_infestation(entity)

    # ==========================================================
    # POI y pacientes
    # ==========================================================

    def create_poi_pool(self):
        # Crea y mezcla el conjunto finito de 10 pacientes y 5 POI vacíos.
        self.poi_pool = [True] * self.TOTAL_PATIENTS
        self.poi_pool += [False] * self.TOTAL_EMPTY_POIS
        self.random.shuffle(self.poi_pool)

    def create_poi(self, position, has_patient):
        poi = POI(self, has_patient)
        self.grid.place_agent(poi, position)
        self.emit_event(
            "poi_created",
            id=poi.unique_id,
            x=position[0],
            y=position[1],
        )
        return poi

    def remove_poi(self, poi, emit_event=True):
        if emit_event and poi.pos is not None:
            self.emit_event(
                "poi_destroyed",
                id=poi.unique_id,
                x=poi.pos[0],
                y=poi.pos[1],
            )
        if poi.pos is not None:
            self.grid.remove_agent(poi)
        poi.remove()

    def place_poi(self, position):
        # Coloca un POI si el objetivo todavía no contiene otro POI.
        if not self.poi_pool or not self.is_interior_position(position):
            return None

        # Las reglas familiares vuelven a tirar si ya hay un POI en la celda objetivo.
        if self.get_entity(position, POI) is not None:
            return None

        # Un POI nuevo elimina primero la infestación de su objetivo.
        infestation = self.get_entity(position, (RatSwarm, RatKing))
        if infestation is not None:
            self.remove_infestation(infestation)

        poi = self.create_poi(position, self.poi_pool.pop())

        # Un POI colocado bajo un doctor se revela inmediatamente.
        if any(doctor.pos == position for doctor in self.doctors):
            self.reveal_poi(poi)

        return poi

    def spawn_round_poi(self):
        # Repite la tirada hasta encontrar un objetivo legal para el POI.
        if not self.poi_pool:
            return None

        while True:
            position = self.random_interior_position()

            if self.get_entity(position, POI) is not None:
                continue

            return self.place_poi(position)

    def count_active_pois(self):
        # Cuenta los POI no identificados y todos los pacientes aún activos.
        poi_count = sum(
            isinstance(entity, POI) and entity.pos is not None
            for entity in self.agents
        )

        patient_count = sum(
            isinstance(entity, Patient) and entity.pos is not None
            for entity in self.agents
        )

        # Los pacientes transportados siguen activos aunque se retiren de la cuadrícula.
        carried_count = sum(
            doctor.carried_patient is not None
            for doctor in self.doctors
        )

        return poi_count + patient_count + carried_count

    def replenish_pois(self):
        # Repone hasta que haya tres POI o pacientes activos o se vacíe el conjunto.
        while self.poi_pool and self.count_active_pois() < self.ACTIVE_POIS_TARGET:
            self.spawn_round_poi()

    def reveal_poi(self, poi):
        # Revela un POI y crea un paciente solo si contiene uno.
        position = poi.pos
        has_patient = poi.has_patient
        self.emit_event(
            "poi_revealed",
            poi_id=poi.unique_id,
            x=position[0],
            y=position[1],
            has_patient=has_patient,
        )
        self.remove_poi(poi, emit_event=False)

        if not has_patient:
            return None

        return self.create_patient(position)

    def create_patient(self, position):
        patient = Patient(self)
        self.grid.place_agent(patient, position)
        self.emit_event(
            "patient_created",
            id=patient.unique_id,
            x=position[0],
            y=position[1],
        )
        return patient

    def remove_patient(self, patient):
        for doctor in self.doctors:
            if doctor.carried_patient is patient:
                doctor.carried_patient = None
        if patient.pos is not None:
            self.grid.remove_agent(patient)
        patient.remove()

    def kill_patient(self, patient):
        if patient not in self.agents:
            return False

        carrier = next(
            (doctor for doctor in self.doctors if doctor.carried_patient is patient),
            None,
        )
        effective_position = patient.pos
        if effective_position is None and carrier is not None:
            effective_position = carrier.pos

        position = list(effective_position) if effective_position is not None else None
        event_data = {"id": patient.unique_id}
        if position is not None:
            event_data["x"], event_data["y"] = position
        self.emit_event("patient_killed", **event_data)
        self.remove_patient(patient)
        self.patients_killed += 1
        self.check_game_end()
        return True

    def kill_hidden_patient(self, poi):
        if not poi.has_patient:
            return False

        self.remove_poi(poi, emit_event=True)
        self.patients_killed += 1
        self.check_game_end()
        return True

    def rescue_patient(self, patient):
        if patient not in self.agents:
            return False

        carrier = next(
            (doctor for doctor in self.doctors if doctor.carried_patient is patient),
            None,
        )
        effective_position = patient.pos
        if effective_position is None and carrier is not None:
            effective_position = carrier.pos

        position = list(effective_position) if effective_position is not None else None
        event_data = {"id": patient.unique_id}
        if position is not None:
            event_data["x"], event_data["y"] = position
        self.emit_event("patient_rescued", **event_data)
        self.remove_patient(patient)
        self.patients_rescued += 1
        self.check_game_end()
        return True

    def resolve_rat_king_cell(self, position):
        # Resuelve pacientes y POI cuando aparece un RatKing en una celda.
        for doctor in self.doctors:
            if doctor.pos != position:
                continue
            self.knock_down_doctor(doctor)

        # Más de un paciente revelado puede compartir una celda de MultiGrid.
        patients = [
            entity
            for entity in self.grid.get_cell_list_contents([position])
            if isinstance(entity, Patient)
        ]
        for patient in patients:
            self.kill_patient(patient)

        poi = self.get_entity(position, POI)
        if poi is None:
            return

        if poi.has_patient:
            self.kill_hidden_patient(poi)
        else:
            self.remove_poi(poi, emit_event=True)

    def knock_down_doctor(self, doctor):
        # Mueve un doctor desde una celda con RatKing hasta la salida exterior más cercana.
        if doctor.carried_patient is not None:
            self.kill_patient(doctor.carried_patient)

        exits = self.EXTERIOR_ENTRANCES
        destination = min(
            exits,
            key=lambda cell: (
                (cell[0] - doctor.pos[0]) ** 2
                + (cell[1] - doctor.pos[1]) ** 2,
                exits.index(cell),
            ),
        )
        previous = doctor.pos
        self.grid.move_agent(doctor, destination)
        self.emit_event(
            "doctor_knocked_down",
            id=doctor.unique_id,
            from_x=previous[0],
            from_y=previous[1],
            to_x=destination[0],
            to_y=destination[1],
        )

    # ==========================================================
    # Fase de entorno y estado del juego
    # ==========================================================

    def run_environment_phase(self):
        # Ejecuta el avance de infestación, el flashover, la limpieza y la reposición de POI.
        if self.game_over:
            return

        self.spawn_round_infestation()

        if self.game_over:
            return

        self.resolve_flashover()
        self.remove_exterior_rat_kings()

        if not self.game_over:
            self.replenish_pois()

        self.check_game_end()

    def finish_game(self, won, reason):
        if self.game_over:
            return
        self.game_over = True
        self.game_won = won
        self.end_reason = reason
        self.running = False
        self.phase = "finished"
        self.emit_event("game_won" if won else "game_lost")

    def check_game_end(self):
        if self.patients_killed >= self.MAX_PATIENTS_KILLED:
            self.finish_game(False, "patients_killed_4")
            return

        if self.house_damage >= self.MAX_HOUSE_DAMAGE:
            self.finish_game(False, "collapse")
            return

        if self.patients_rescued >= self.PATIENTS_TO_RESCUE:
            self.finish_game(True, "rescued_7")

    def get_statistics(self):
        # Devuelve un resumen, incluidos los recuentos ocultos de las estadísticas.
        patients_on_board = sum(
            isinstance(entity, Patient) and entity.pos is not None
            for entity in self.agents
        )
        patients_carried = sum(
            doctor.carried_patient is not None for doctor in self.doctors
        )
        patients_hidden = sum(
            isinstance(entity, POI) and entity.has_patient
            for entity in self.agents
        )
        patients_in_pool = sum(self.poi_pool)

        return {
            "strategy": self.strategy,
            "seed": self.seed,
            "num_agents": self.num_agents,
            "result": (
                "victory" if self.game_over and self.game_won
                else "defeat" if self.game_over
                else "running"
            ),
            "end_reason": self.end_reason,
            "turns_completed": self.turn,
            "doctor_turns_started": self.doctor_turns_started,
            "patients_rescued": self.patients_rescued,
            "patients_killed": self.patients_killed,
            "house_damage": self.house_damage,
            "patients_on_board": patients_on_board,
            "patients_carried": patients_carried,
            "patients_hidden": patients_hidden,
            "patients_in_pool": patients_in_pool,
        }

    def step_doctor_action(self):
        # Ejecuta internamente exactamente una acción del doctor activo.
        if self.phase != "doctor":
            raise ValueError("Current phase is not doctor.")

        doctor = self.doctors[self.active_doctor_index]

        if not self.doctor_turn_started:
            doctor.start_turn()
            self.doctor_turn_started = True
            self.doctor_turns_started += 1
            self.emit_event(
                "doctor_turn_started",
                id=doctor.unique_id,
                action_points=doctor.action_points,
            )

        previous_event_count = len(self.events)
        previous_completed = doctor.turn_completed
        doctor.step()

        if len(self.events) == previous_event_count and doctor.turn_completed == previous_completed and not self.game_over:
            raise RuntimeError(f"Doctor {doctor.unique_id} did not act or end its turn.")

        if doctor.turn_completed:
            self.emit_event(
                "doctor_turn_ended",
                id=doctor.unique_id,
                action_points=doctor.action_points,
            )
            if not self.game_over:
                self.phase = "environment"

        if self.game_over:
            self.phase = "finished"

    def step_doctor(self, clear_events=True):
        # Ejecuta el turno completo del doctor activo.
        if clear_events:
            self.events = []

        if self.game_over:
            self.phase = "finished"
            return list(self.events)

        if self.phase != "doctor":
            raise ValueError("Current phase is not doctor.")

        while self.phase == "doctor" and not self.game_over:
            self.step_doctor_action()

        return list(self.events)

    def step_environment(self, clear_events=True):
        # Ejecuta la fase de entorno completa.
        if clear_events:
            self.events = []

        if self.game_over:
            self.phase = "finished"
            return list(self.events)

        if self.phase != "environment":
            raise ValueError("Current phase is not environment.")

        self.emit_event("environment_started")
        self.run_environment_phase()

        if not self.game_over:
            self.emit_event("environment_ended")
            self.turn += 1
            self.active_doctor_index = (
                self.active_doctor_index + 1
            ) % len(self.doctors)
            self.doctor_turn_started = False
            self.phase = "doctor"
        else:
            self.phase = "finished"

        return list(self.events)

    def step_complete_turn(self):
        # Finaliza el turno actual del doctor y su fase de entorno.
        self.events = []

        if self.game_over:
            self.phase = "finished"
            return list(self.events)

        if self.phase == "doctor" and not self.game_over:
            self.step_doctor(clear_events=False)

        if self.phase == "environment" and not self.game_over:
            self.step_environment(clear_events=False)

        return list(self.events)

    def step(self):
        # Ejecuta un turno completo y recopila el estado resultante del modelo.
        events = self.step_complete_turn()
        self.datacollector.collect(self)
        return events

    
    # Eventos


    def emit_event(self, event_type, **data):
        # Registra un evento en la simulación.
        event = {"sequence": len(self.events) + 1, "type": event_type}
        event.update(data)
        self.events.append(event)
