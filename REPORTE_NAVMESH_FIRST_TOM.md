# TOM — Reporte: refactor de navegación NavMesh-first

**Branch:** `fix/navmesh-colliders` (sin commit, sin merge)
**Estado:** implementado y compilado fuera del Editor (Roslyn de Unity 6000.4.9f1, `Assembly-CSharp` y `Assembly-CSharp-Editor` sin errores). **No verificado en juego.** El wall scraping no se declara resuelto hasta probarlo en Play Mode.

Principio aplicado: EnemyAI decide **qué** hacer, NavMeshAgent decide **cómo** llegar, EnemyMotor **ejecuta**, Reaction conserva la autoridad de combate.

---

## 1. Arquitectura anterior vs. nueva

### Antes

```
EnemyAI ──TrySteer──► EnemyNavigation
                        ├─ SampleReachableFrom (hasta 4 CalculatePath + raycasts por frame)
                        ├─ SetDestination
                        ├─ NextCorner: dirección recta al siguiente vértice del path
                        │   (avanzaba solo a < 0.12 m del vértice)
                        └─ desiredVelocity: casi nunca usado
                      ──► dirección normalizada ──► EnemyMotor (velocidad fija)
Atascos de chase → empuje directo al jugador con raycasts (ApproachWithoutNavMesh)
Home trail → paso directo con raycasts primero, NavMesh después
```

El agente solo calculaba el path; el "cómo moverse" lo hacía nuestro código, y llevaba la cápsula al vértice pegado al muro.

### Ahora

```
EnemyAI (decide destino) ──TryNavigate(goal)──► EnemyNavigation (adaptador)
                                                  ├─ SetDestination solo si el destino se movió > 0.5 m
                                                  │   o se perdió el path (máx. 1 vez cada 0.1 s)
                                                  ├─ lee pathPending / pathStatus / hasPath / remainingDistance
                                                  └─ devuelve NavStatus + agent.desiredVelocity
                                                ──► EnemyMotor.SetMoveVelocity(desiredVelocity, agent.speed)
EnemyMotor: único que mueve el cuerpo (CharacterController); sincroniza al agente en LateUpdate.
NavMeshAgent: path, esquinas, steering, avoidance, braking (updatePosition/updateRotation = false).
```

Fallbacks de física (raycasts) **solo** cuando no hay NavMesh utilizable (`NoNavMesh` / `OffNavMesh`).

### Estados de navegación (`EnemyNavigation.NavStatus`)

| Estado | Significado | Qué hace el motor |
|---|---|---|
| `NoNavMesh` | Sin agente, agente deshabilitado o escena sin bake | Lo decide el caller (fallback explícito) |
| `OffNavMesh` | Agente activo pero fuera del NavMesh | Fallback explícito; EnemyMotor intenta re-colocarlo cada 0.5 s |
| `Pending` | Path en cálculo o velocidad aún en cero | `Stop()` — **nunca** empuje directo |
| `Moving` | Path completo, siguiendo `desiredVelocity` | `SetMoveVelocity` |
| `MovingPartial` | Destino no alcanzable completo; va al punto más cercano | `SetMoveVelocity` |
| `Arrived` | Llegó al final del path | `Stop()` |
| `Invalid` | Path inválido | `Stop()` + cuenta como atasco |

---

## 2. Archivos modificados

| Archivo | Cambio |
|---|---|
| `Assets/Game/Scripts/Enemy/EnemyNavigation.cs` | Reescrito como adaptador NavMesh-first |
| `Assets/Game/Scripts/Enemy/EnemyMotor.cs` | `SetMoveVelocity` (throttle 0..1), `RequestedVelocity`, sincronización del agente, estado de request por enemigo |
| `Assets/Game/Scripts/Enemy/EnemyAI.cs` | Call sites de chase/crumbs/last-seen/opening rush/regreso usan `TryNavigate`; recuperación de atasco con repath; `LocomotionOwner` para debug |
| `Assets/Game/Scripts/Enemy/EnemyPatrol.cs` | Patrol usa `TryNavigate`; raycasts solo sin NavMesh |
| `Assets/Game/Scripts/Enemy/EnemyNavigationDebug.cs` | Conectado; apagado por defecto; lee estado nativo del agente |
| `Assets/Game/Scripts/Editor/EnemyNavMeshBakeUtility.cs` | Ya no sobrescribe el Surface; defaults solo al crear uno nuevo |
| `Assets/Game/Scenes/Valcyr_B1_Final.unity` | Layers del Surface; 9 modifiers de `Gameplay_Interactions` → Ignore From Build |

Sin cambios en: `EnemyReactionChart`, `EnemyCombatController`, `EnemyRangedCombatController`, `EnemyHealth`, prefabs, animaciones, stats.

---

## 3. Métodos

### Eliminados (`EnemyNavigation`)

| Método | Motivo |
|---|---|
| `NextCorner` | Duplicaba el steering de esquinas del agente; causa principal del scraping |
| `SteerAgentToward` | Reemplazado por `Navigate` / `ReadAgent` (desiredVelocity primero) |
| `TrySteerCornersOnly` | Redundante: era "ir por corners al jugador"; ahora `TryNavigate` |
| `SampleReachableFrom` | Hasta 4 `CalculatePath` + raycasts por frame por enemigo; `SetDestination` ya proyecta el destino al NavMesh |
| `SampleReachable` | Sin callers |
| `PhysicsBlocked` | Solo lo usaba `SampleReachableFrom` |

### Nuevos (`EnemyNavigation`)

- `Navigate(motor, goal, out desiredVelocity)` — núcleo; solo lee, no mueve.
- `TryNavigate(motor, goal)` — Navigation es dueño del motor ese frame; escribe velocidad o `Stop()`.
- `NavStatus`, `IsMoving`, `UsesFallback`.
- `ForceRepath(motor)` — recuperación de atasco.
- `SnapToNavMesh(pos, out hit)` — `SamplePosition` de radio 0.75 sin path (para registrar last-seen).

### Simplificados

- `TrySteer` — mismo contrato (dirección), ahora derivado de `desiredVelocity`. Solo lo usa **Reaction StepBack**.
- `ResetPath` — también limpia el request cacheado del motor.
- `EnemyAI.ApproachChaseTarget`, `TickLostDetectBreadcrumbPursue`, `TickFollowLastSeenTrail`, `ApproachByPathCorners`, `TickOpeningRushApproach`, `TickReturnToPatrol`, `TickHomeTrailReturn`, `EnemyPatrol.Tick` — un `TryNavigate` + fallback explícito solo sin NavMesh.
- `EnemyAI.TickApproachStuck` — en chase con NavMesh hace `ForceRepath` en vez de empujar al jugador.
- `EnemyAI.RecordSighting` — `SnapToNavMesh` en vez de `SampleReachableFrom`.

### Conservados y por qué

| Método | Callers | Motivo |
|---|---|---|
| `TryUnblockedDir` | `LooseStrafe` (Hold/Strafe), StepBack fallback, fallbacks sin NavMesh | Strafe de combate no usa path por diseño (no se toca combate); escenas sin bake (BattleRing) |
| `HasAgent` | EnemyAI | Consulta de estado |
| `HasLineOfSight` / `IsGeometryBlocked` | Detección y breadcrumbs | Visibilidad, no navegación |
| `PathLength` | `EnemyPatrol.SelectNearestWaypoint` | Solo al reanudar patrol, no por frame |
| `ApproachWithoutNavMesh` (EnemyAI) | Fallbacks `NoNavMesh`/`OffNavMesh` | Caso excepcional identificado; ahora registra fallback en el debug |

---

## 4. Responsabilidades delegadas a Unity

- Cálculo de rutas y re-planeo ante cambios (`SetDestination`, `autoRepath`).
- Esquinas y steering (`desiredVelocity`, `steeringTarget`).
- Avoidance entre enemigos (`ObstacleAvoidanceType` High Quality ya en los prefabs).
- Frenado al acercarse al destino (`autoBraking`) — ahora llega al motor como throttle.
- Proyección del destino al NavMesh (antes `SampleReachableFrom`).
- Caminos parciales hacia destinos inalcanzables.

---

## 5. EnemyMotor: velocidad y sincronización

- `SetMoveVelocity(velocity, referenceSpeed)`: dirección = la del agente; magnitud → `throttle = |desiredVelocity| / agent.speed` (0..1). El motor aplica `GetActiveSpeed() * throttle`, así que la velocidad configurada de cada enemigo (moveSpeed, chaseSpeed, patrolSpeed, strafe scale) sigue mandando y el frenado/evitación del agente no se pierde.
- `SetMoveDirection`, `SetMoveAndFacing`, `Stop` resetean throttle a 1 → **comportamiento idéntico** para Reaction/combate.
- `updatePosition = false`, `updateRotation = false` se conservan. El agente nunca mueve el Transform.
- `LateUpdate`: `agent.nextPosition = transform.position` como antes. Además:
  - Si tras eso el agente quedó a más de 1 m del cuerpo (knockback, leap, empuje) o está fuera del NavMesh, se intenta `Warp` al punto del NavMesh más cercano **como máximo cada 0.5 s** y solo si ese punto está a menos de 0.5 m del cuerpo (evita bucles de Warp). No hay Warp por frame.
  - Cada Warp limpia el request para forzar un path nuevo.

---

## 6. NavMesh / Bake

### Radio de bake: 0.20 vs 0.35

| Fuente | Valor |
|---|---|
| `ProjectSettings/NavMeshAreas.asset` (Humanoid, hoy) | `agentRadius 0.35`, `height 0.91`, `climb 0.9` |
| Mismo archivo en el último commit | `0.2`, `0.5`, `0.75` |
| **NavMeshData horneado actual** (`Valcyr_B1_Final/NavMesh-NavMesh Surface 1.asset`, 13:18) | **`agentRadius 0.20`, `height 0.91`** (leído del binario) |

Conclusión: **el NavMesh cargado hoy se horneó con radio 0.20**; el 0.35 se puso después y **no se ha re-horneado**. Hay que re-hornear para que el valor del Inspector tenga efecto. No cambié el radio.

Otra señal: ese asset pasó de 3.2 MB (commit) a 131 KB. Con el Surface que incluía **solo el layer `Walkable`** (`m_Bits: 8`) los muros en `Default` no entraban al bake → el NavMesh pasaba por debajo de las paredes. Eso por sí solo explica choques contra muros.

### Cambios aplicados

- **Surface de Valcyr:** Use Geometry **Physics Colliders** (ya estaba), **Include Layers = `Default` + `Walkable` + `CameraTransparent`** (antes solo `Walkable`).
  - `Default`: muros, props y la mayoría de colliders de nivel.
  - `Walkable`: pisos, rampas y colliders de pasillo secreto.
  - `CameraTransparent`: muros/escaleras transparentes a cámara (`ColliderStairs`, `Tunnel Floor (4/5/7)`, etc.).
  - **Excluido a propósito `Enemy`**: ahí viven los enemigos; ver riesgos.
- **`EnemyNavMeshBakeUtility`:** ya **no** fuerza `RenderMeshes` / `Everything` / voxel variable. Bakea con la configuración de cada Surface (fuente única de verdad). Solo si la escena no tiene Surface crea uno con: Physics Colliders, `Default+Walkable+CameraTransparent`, voxel 0.05, min region 0.5. Al bakear muestra agente, radio, altura, geometría, layers y voxel, y avisa si un Surface no usa Physics Colliders.
- **NavMeshModifiers:** se conservan los 99. Los 9 de `Gameplay_Interactions` cambian de `Not Walkable` a **Ignore From Build** porque contienen objetos dinámicos (puertas `DoorSlideUp`, `HorizontalDoubleDoor`, `Breakable Gate`, `ROQUE_BreakableWall`, `electric_door`, escaleras). Hornear una puerta cerrada bloquearía el paso aunque luego se abra.
- No se agregó ningún `NavMeshObstacle`.

### Colliders fuera del bake que requieren decisión tuya (no modificados)

En layer `Enemy` (no se hornean):

- `ROOMS/B1 TrashRoom/Walls_And_Fences/WALL-CrawlingRobotsFightBlock`
- `ROOMS/ElevatorRoom/Colliders/Final Corridor Collider` y `(1)`
- `HALLWAYS/CentralHallway/Colliders/Collider`

Si son muros permanentes → moverlos a `Default`. Si se activan/desactivan en gameplay (arenas de pelea) → son el caso legítimo para un `NavMeshObstacle` con Carve **solo en ellos**.

---

## 7. Debug visual (`EnemyNavigationDebug`)

Agregar el componente al **GameObject raíz del enemigo** (el que tiene `CharacterController`; ahí llegan los contactos) y activar **Show Debug**. Apagado por defecto; con todos apagados el costo es una búsqueda en diccionario vacío por llamada de navegación.

| Gizmo | Color |
|---|---|
| Path completo del agente + vértices | azul |
| Destino snapped del agente | cubo blanco |
| Goal pedido por EnemyAI | esfera blanca tenue |
| Steering target nativo (`agent.steeringTarget`) | magenta |
| `agent.desiredVelocity` | cyan |
| Velocidad pedida a EnemyMotor (`RequestedVelocity`) | verde |
| Velocidad física real (`CharacterController.velocity`) | rojo |
| Posición interna del agente (`nextPosition`) | naranja |
| Posición física del cuerpo | amarillo |
| Contactos laterales con paredes | puntos rojos + normal |

Etiqueta en escena:

- `owner`: quién tiene la locomoción (Chase, Patrol, LastSeenTrail, Breadcrumbs, ReturnToPatrol, OpeningRush, Strafe, Reaction: Hold / StepBack / Defend, Attack, Alert, Fixed, o motor: Knockback / HitStun / Special move).
- `reaction`: estado del Reaction Chart.
- `nav`: `NavStatus` + estado del path (`pending`, `PathComplete`, `PathPartial`, `PathInvalid`, `off NavMesh`).
- `fallback`: fallback activo (`ApproachWithoutNavMesh`, `TryUnblockedDir (no NavMesh)`, `Stuck: ForceRepath`…).
- `wall hits/s` y `agent drift` (distancia agente↔cuerpo).

Cómo leerlo:

- Azul atraviesa una pared → **bake**.
- Azul bien, cyan no sigue al azul → **steering/avoidance**.
- Cyan bien, verde distinto → **adaptador/motor**.
- Verde bien, rojo distinto + puntos rojos → **ejecución física / colisiones**.
- `agent drift` alto sostenido → **sincronización**.
- `owner` cambiando cada frame → **conflicto de autoridad**.

---

## 8. Compatibilidad por tipo de enemigo

| Prefab | moveType | Navegación |
|---|---|---|
| Soldier-Melee | Mobile | NavMesh terrestre |
| Soldier-Defender | Mobile | NavMesh terrestre |
| Soldier-Shooter | Mobile | NavMesh terrestre |
| Crawling-Robot | Mobile | NavMesh terrestre (radio del agente limitado por EnemyMotor como antes) |
| Flying-Robot | Mobile | NavMesh terrestre — usa el mismo CharacterController/EnemyMotor; `SpriteHover` es solo visual. Sin locomoción de vuelo propia; no se le forzó nada nuevo |
| Turret | Fixed | No navega (rama `Fixed`, `motor.Stop()`) |

Reaction / combate sin cambios de lógica:

- Hold y Strafe (`LooseStrafe`) siguen con `TryUnblockedDir` + `ResetPath` (strafe deliberadamente sin path).
- StepBack sigue con `TrySteer` (ahora la dirección sale de `desiredVelocity`).
- Attack lock, Defend, Alert, Knockback, HitStun, leap (`suppressLocomotion`) intactos.
- La jerarquía de `EnemyAI.Update` no cambió: cada rama hace `return`; solo una escribe el motor por frame.

---

## 9. Performance

- Por enemigo navegando y por frame: lectura de propiedades del agente + como máximo un `SetDestination` cada 0.1 s y solo si el destino se movió > 0.5 m.
- Eliminado: hasta 4 `NavMesh.CalculatePath` + raycasts por frame en `SampleReachableFrom` (chase y registro de last-seen).
- `agent.path.corners` (alloca) solo se lee en `OnDrawGizmos` con debug activo, en Editor.
- `PathLength` solo al reanudar patrol.
- Sin persecución mientras Reaction tiene autoridad (las ramas de Reaction retornan antes).

---

## 10. Cambios necesarios en el Inspector (tú)

1. Recargar la escena si Unity pide recargar (YAML editado fuera del Editor).
2. **Re-hornear** el NavMesh Surface de Valcyr (botón Bake del Surface o `Tools > ARPG > AI > Bake NavMesh Surfaces In Open Scenes`; ambos dan el mismo resultado ahora).
3. Confirmar en el diálogo/log: `radius=0.35` (o el que decidas), `geometry=PhysicsColliders`, `layers=Default,Walkable,CameraTransparent`.
4. Decidir el radio: 0.35 es lo que hay en Project Settings. Con 0.35, verifica puertas y pasillos angostos; si se cierran, bájalo (p. ej. 0.25). No subirlo para "tapar" problemas.
5. Decidir los 4 colliders en layer `Enemy` (sección 6).
6. Guardar escena.

---

## 11. Pruebas en el Editor (paso a paso)

**Preparación**

1. Re-hornear (sección 10).
2. Con NavMesh visible (AI Navigation overlay), revisar: azul continuo en pasillos, sin azul sobre muros/techos, sin azul atravesando muros, rampas/escaleras cubiertas, puertas abiertas con azul en el umbral.
3. Agregar `EnemyNavigationDebug` a 1–2 enemigos (Soldier-Melee, Crawling-Robot) y activar Show Debug.

**Navegación**

4. Línea recta: el enemigo persigue sin titubeos; `owner: Chase`, `nav: Moving`.
5. Esquina de 90° / pasillo en L: el jugador dobla, el enemigo sigue el azul; observar `wall hits/s` en la esquina.
6. Pasillos en U y S, puertas y pasillos estrechos.
7. Obstáculo grande en medio de un cuarto: lo rodea.
8. Cambiar de dirección bruscamente: el path se actualiza (azul cambia) sin jitter.
9. Jugador en zona inalcanzable: el enemigo va al punto más cercano (`MovingPartial` → `Arrived`) y se queda, no empuja contra la pared.
10. Atasco: si queda trabado, debe aparecer `fallback: Stuck: ForceRepath` como máximo cada ~0.85 s, no en cada frame.

**Reaction y combate**

11. Entrar al círculo: `owner` pasa a `Strafe` / `Reaction: Hold` / `Reaction: StepBack`; la persecución se detiene.
12. Salir del círculo: vuelve a `Chase` sin saltos.
13. Ataques, bloqueo (Defend), strafe, step-back sin cambios visibles.
14. Knockback y dash/leap: después, `agent drift` vuelve a ~0 en menos de 1 s.
15. Fixed (Turret): no se mueve; `owner: Fixed`.
16. Patrol y regreso a patrol (perder al jugador): camina por el NavMesh sin raspar.

**Escena sin NavMesh (BattleRing u otra sin bake)**

17. Los enemigos siguen acercándose con `fallback: ApproachWithoutNavMesh`.

---

## 12. Riesgos y posibles regresiones

1. **El wall scraping podría persistir aunque el steering sea nativo.** `desiredVelocity` también apunta a la siguiente esquina; el margen al muro lo da el radio del bake. Si con el bake corregido y el radio actual sigue raspando, documentar con el debug antes de agregar lógica nueva (no se implementó smoothing/CapsuleCast por instrucción).
2. **Bake con `Default` incluido** también hornea props de `Default` (ahora Not Walkable por modifiers). Revisar que mesas/cajas no generen islas de azul encima.
3. **`Gameplay_Interactions` ignorado en el bake:** con una puerta cerrada el path la atraviesa y el enemigo se detiene contra ella (cuenta como atasco → repath). Si molesta, `NavMeshObstacle` con Carve solo en esas puertas.
4. **Frenado (`autoBraking`)**: el enemigo desacelera al acercarse a destinos intermedios (crumbs, waypoints). Si se siente "stop-and-go" en crumbs, desactivar Auto Braking en el agente de ese prefab (cambio de prefab: pendiente de tu aprobación).
5. **Velocidad efectiva**: antes el enemigo iba siempre a velocidad plena; ahora puede ir más lento por avoidance entre enemigos o frenado. Es lo esperado, pero cambia la sensación.
6. **Home trail** ahora va crumb a crumb con el agente (antes paso directo con raycasts). Crumbs inalcanzables se saltan.
7. **`CharacterPushApart.LateUpdate`** también llama `controller.Move` (separación entre personajes). No es navegación y no se tocó; si corre después de `EnemyMotor.LateUpdate`, el agente se sincroniza con un frame de retraso (impacto mínimo; el resync de >1 m lo corrige).
8. **Escena editada fuera del Editor**: si Unity tenía la escena abierta con cambios sin guardar, al recargar puede pedir elegir versión. Elegir recargar desde disco.
9. **Compilación**: verificada con el compilador de Unity fuera del Editor; falta confirmar en el Editor (Console sin errores).

---

## 13. Pruebas pendientes dentro del Editor

- [ ] Console sin errores tras recompilar.
- [ ] Re-bake con radio confirmado y layers nuevos; inspección visual del azul.
- [ ] Escenarios 4–17 de la sección 11.
- [ ] Decisión sobre los 4 colliders en layer `Enemy`.
- [ ] Decisión sobre `autoBraking` si hay stop-and-go.
- [ ] Confirmar o descartar el wall scraping con `wall hits/s` en esquinas en L.
