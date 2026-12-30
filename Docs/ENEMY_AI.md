# IA de enemigos

> Auditoría: 2026-12-23. Describe el commit `60d146d3` de `fix/navmesh-colliders` (local, sin push).
> No verificado en Play Mode.

## Regla de diseño

Dentro de su rango, Reaction tiene prioridad sobre la persecución. Al salir, libera el control y el enemigo vuelve a perseguir, patrullar o quedar en idle.

## Responsabilidades

| Capa | Script | Función |
|---|---|---|
| Decisión y estados | `EnemyAI` | Elige una rama de locomoción por frame |
| Reacción | `EnemyReactionChart` | Sortea Press, StepBack, Hold, Defend o Shoot. No mueve |
| Lectura del jugador | `PlayerIntentSignals` | Ataques, fin de combo y hechizos |
| Navegación | `EnemyNavigation` + `NavMeshAgent` | Ruta y velocidad deseada |
| Movimiento | `EnemyMotor` | Locomoción, gravedad, knockback, hit stun |
| Ataque (base) | `EnemyAttackController` | Lo común a las dos armas: cuándo se puede atacar, cuenta atrás en órbita, turno, aturdimiento |
| Ataque (armas) | `EnemyCombatController`, `EnemyRangedCombatController` | Golpe, dash y salto / proyectil, rayo y marcador |
| Memoria de posiciones | `PositionTrail` | Dónde vio al jugador y sus propias huellas |
| Turnos de ataque | `EnemyAttackScheduler` | 1 atacante a la vez y 0.35 s entre ataques, por defecto |
| Posiciones | `EnemySurroundGroup` | Reparte lugares alrededor del jugador |
| Daño | `EnemyHealth`, `EnemyStatusEffects`, `EnemyAffinity` | Salud, interrupción, estados |
| Animación | `EnemyTopDownAnimDriver` | Parámetros direccionales |

## Prioridad en `EnemyAI.Update`

1. Solo patrulla / retenido por evento o cayendo al aparecer (`EnemyMotor.IsDropping`)
2. Alerta
3. Ataque en curso
4. Defend activo
5. Actualización de Reaction, y Defend si salió sorteado
6. Enemigo fijo
7. Dentro del rango de detección: opening rush → Hold → StepBack → strafe
8. Persecución
9. Sin jugador detectado: regreso, última posición vista, patrulla

Los pasos 7 y 8 corresponden al estado "persiguiendo". Cada rama termina con `return`, así que `EnemyAI` no da dos órdenes de movimiento en el mismo frame.

## Regreso a la ruta

1. Al perder al jugador, va al último punto donde lo vio y espera `lastSeenWait` una sola vez.
2. Con NavMesh, el agente lo lleva al waypoint alcanzable más cercano. Al llegar a él termina el regreso y retoma la patrulla.
3. Sin NavMesh, primero desanda sus propias huellas, de la más nueva a la más antigua (`useHomeTrail`).
4. Sin waypoints asignados, vuelve a su punto de aparición.

El centro de los waypoints solo sirve para medir la correa (`patrolLeashRadius`): puede caer dentro de una pared.

## Velocidades

`EnemyAI` es el único que decide la velocidad (`ResolveSpeed` y `SetSpeed`). `EnemyMotor` solo la aplica.

| Movimiento | Campo | Si vale 0 |
|---|---|---|
| Patrulla | `patrolSpeed` | `EnemyMotor.moveSpeed` |
| Persecución, opening rush, jugador perdido | `chaseSpeed` | `EnemyMotor.moveSpeed` |
| Regreso a la ruta | `returnToPatrolSpeed` | `chaseSpeed`; si también es 0, `patrolSpeed` × 1.5 |
| Strafe y StepBack | velocidad de persecución × `strafeSpeedScale` | |
| Hold | velocidad de persecución × el menor entre `strafeSpeedScale` y `holdStrafeSpeed` | |

En el Inspector de `EnemyAI`:

- **Speeds In Use** (siempre visible): velocidad final de cada movimiento y el campo del que sale.
- **Active Now** (en Play): movimiento, reacción y velocidad activos en ese momento.
- Los campos que no aplican con las opciones actuales se ocultan. Sus valores se conservan.

Las constantes de ajuste comunes a todos los enemigos están juntas y con nombre en `EnemyAI`.

## Quién mueve el cuerpo

`EnemyMotor` ejecuta la locomoción, pero **no es el único** que llama a `CharacterController.Move`:

| Script | Cuándo |
|---|---|
| `EnemyMotor` | Cada frame |
| `EnemyCombatController` | Paso de ataque, dash, salto parabólico y retroceso |
| `CharacterPushApart` | `LateUpdate`, para separar personajes |

Solo el salto parabólico desactiva el motor (`suppressLocomotion`). En el paso y el dash plano, el motor sigue aplicando gravedad.

Durante la preparación, el dash y el retroceso, el sprite mira en la dirección del golpe aunque el cuerpo se mueva hacia otro lado: `EnemyCombatController` la fija en `EnemyTopDownAnimDriver.FacingOverride` y la suelta al terminar.

Los soldados tienen clips de Walk y Run en un mismo árbol (`SoldierX-Locomotion`, parámetro `RunBlend`). `EnemyAI.IsRunning` decide: Run al ir hacia el jugador a velocidad de persecución (persecución, embestida inicial, rastro y último punto visto); Walk en patrulla, strafe, paso atrás y regreso. `EnemyTopDownAnimDriver` espera 0.2 s antes de cambiar en movimiento, para que no parpadee en el borde de la órbita. Un Animator sin `RunBlend` no cambia.

## Distancias

| Campo | Significado |
|---|---|
| `detectDistance` / `detectBackDistance` | Detección frontal / trasera |
| `disengageDistance` | Distancia a la que abandona la persecución |
| `stopDistance` | Órbita: termina el acercamiento y empieza el strafe |
| `attackDistance` | Alcance del ataque |

No existe un campo llamado "rango de reacción". `EnemyReactionChart` sortea hasta `disengageDistance` durante la persecución, mientras que `EnemyAI` solo ejecuta Hold y StepBack dentro del rango de detección. Ver [KNOWN_ISSUES.md](KNOWN_ISSUES.md), E3.

## Arquetipos

| Prefab | Tipo | Ataque | Detección / abandono | Notas |
|---|---|---|---|---|
| Soldier-Melee | Móvil | Melee | 8 / 18 | Opening rush |
| Soldier-Defender | Móvil | Melee | 6 / 12 | `canDefend` |
| Soldier-Shooter | Móvil | Distancia; melee solo de cerca | 6 / 12 | Órbita 6 |
| Crawling-Robot | Móvil | Dash con salto + disparo | 6 / 12 | Siempre detecta al jugador |
| Flying-Robot | Móvil | Dash + disparo | 10 / 20 | **Vuelo solo visual**: navega por el suelo |
| Turret | Fijo | Distancia | 10 / 14 | No se desplaza |
| VenomRoach | Propio | Veneno | 5 | No usa esta arquitectura |

Los seis primeros comparten los mismos componentes en el mismo orden y se diferencian por configuración. Los waypoints son propios de cada instancia en la escena. `EnemyAffinity.isRobot` solo está activo en Crawling-Robot y Flying-Robot. `VenomRoach` (`Assets/Mathra/`) tiene su propia IA, movimiento y salud.

Los robots disparan desde el ojo del sprite: `SpriteEyePoint` guarda su posición en píxeles por vista. Si se añaden o cambian frames de Idle o Walk, hay que agregarlos ahí. Los demás tiradores usan `DirectionalShootPoint`.

`EnemyLegSteps` (Crawling-Robot) suena mientras camina en el piso: un golpe corto repetido, con tono e intervalo distintos en cada paso. Entre todos los robots suenan como máximo 5 pasos a la vez (`MaxStepsAtOnce`).

El láser hace daño en el instante del disparo; `EnemyBeamTrail` solo borra la línea desde el ojo hasta el impacto.

`shootTimedFromAfar` (activo en Flying-Robot): fuera del alcance del golpe, el ataque temporizado es un disparo, aunque el enemigo no haya llegado a su órbita. Requiere línea de visión y estar dentro del `attackDistance` del disparo. Sin esta opción, un tirador con Keep Distance solo dispara por tiempo desde la órbita. Con Close In (Crawling-Robot) ya se dispara por tiempo desde lejos, y también se requiere línea de visión fuera del alcance del golpe.

## Navegación

- El agente calcula la ruta. `EnemyNavigation.TryNavigate` entrega `desiredVelocity` a `EnemyMotor`.
- El pivote del enemigo queda por debajo del suelo que pisa. Toda consulta al NavMesh parte de `EnemyMotor.FeetPosition`; si no, donde hay dos niveles superpuestos el agente se engancha al de abajo.
- Hold y strafe no usan rutas: sondean con raycasts (`TryUnblockedDir`).
- Sin NavMesh (por ejemplo, `BattleRing`) se usa `ApproachWithoutNavMesh`.
- No hay `NavMeshLink`: los enemigos no pueden cruzar huecos ni saltar entre plataformas.
- `EnemyNavigationDebug` muestra ruta, velocidades, contactos y la rama activa. Está en los seis prefabs; se activa con **Show Debug**.

### Bake de `Valcyr_B1_Final`

| Dato | Valor |
|---|---|
| Fecha | 2026-12-22 14:43 |
| Radio / altura / escalón | 0.50 / 0.91 / 0.9 |
| Geometría | Physics Colliders |
| Layers | Default, Walkable, CameraTransparent |
| Voxel | 0.05 |

### Tamaño real del cuerpo

El `CharacterController` escala con el Transform:

| Enemigo en Valcyr | Escala | Radio efectivo | Altura efectiva |
|---|---|---|---|
| Soldier-Melee | 3.5 | 0.49 | 1.75 |
| Crawling-Robot | 3.5 | 0.49 | 1.75 |
| Flying-Robot | 3.5 | 0.49 | 1.75 |

El bake usa radio 0.50, así que las rutas ya dejan espacio para el cuerpo real.

## Informes previos

- [AUDITORIA_WALL_SCRAPING_TOM.md](../AUDITORIA_WALL_SCRAPING_TOM.md): describe el código **anterior** a la refactorización y calcula las medidas a escala 1.
- [REPORTE_NAVMESH_FIRST_TOM.md](../REPORTE_NAVMESH_FIRST_TOM.md): describe la refactorización actual. Sus datos de bake (radio 0.35, pendiente de re-hornear) ya no son vigentes.
