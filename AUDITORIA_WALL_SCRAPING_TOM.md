# Auditoría TOM — Wall scraping en la persecución de enemigos

**Proyecto:** TOM (Unity) · **Escena:** `Assets/Game/Scenes/Valcyr_B1_Final.unity`
**Branch al momento de la auditoría:** `fix/navmesh-colliders`
**Alcance de este documento:** solo diagnóstico. No incluye cambios de comportamiento.

---

## Resumen ejecutivo

- El path del NavMesh es correcto: el enemigo sí logra rodear obstáculos y esquinas.
- El raspado no viene del bake ni de la falta de un `NavMesh Obstacle`. Viene de **cómo se ejecuta** ese path.
- Hoy el `NavMeshAgent` solo calcula la ruta. El desplazamiento físico lo ejecuta `EnemyMotor` empujando el `CharacterController` **en línea recta hacia la siguiente esquina del path**.
- Esa esquina queda a `0.20 m` del muro (radio del bake Humanoid), pero la cápsula del enemigo choca a unos `0.22 m` del muro (radio `0.14` + skin width `0.08`). Al llegar a la esquina, la cápsula toca la pared y el `CharacterController` se desliza sobre ella hasta dar la vuelta. Ese deslizamiento es el scraping.
- Además, el `NavMesh Surface` de la escena solo incluye el layer `Default`, y hay colliders de nivel (pisos, rampas y al menos un muro) en otros layers que **no entran al bake**. En esas zonas el path puede atravesar geometría física real.
- Existe un componente de debug (`EnemyNavigationDebug`) ya escrito, pero nadie lo alimenta todavía: dibujaría path/esquina/target si `EnemyNavigation` registrara el steering.

---

## 1. Problema reportado

> Los enemigos calculan correctamente las rutas del NavMesh y logran rodear obstáculos, pero durante los giros en L chocan físicamente contra las paredes y se deslizan sobre ellas hasta alcanzar la esquina.

Restricciones del solicitante:

- No resolverlo aumentando indiscriminadamente el radio del NavMesh.
- No agregar `NavMesh Obstacle` a todas las paredes.
- Reaction mantiene prioridad sobre Navigation.
- No modificar ataque, bloqueo, strafe, hurt ni dash.
- `EnemyMotor` debe seguir siendo el único que mueve físicamente al enemigo.
- No permitir que `NavMeshAgent` y `CharacterController` muevan el Transform a la vez.
- No modificar globalmente los prefabs sin justificarlo.

---

## 2. Archivos revisados

| Archivo                                                    | Rol                                                                                                         |
| ---------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------- |
| `Assets/Game/Scripts/Enemy/EnemyNavigation.cs`             | Steering: SampleReachableFrom, TrySteer, TrySteerCornersOnly, SteerAgentToward, NextCorner, TryUnblockedDir |
| `Assets/Game/Scripts/Enemy/EnemyMotor.cs`                  | Único ejecutor de movimiento físico (CharacterController)                                                   |
| `Assets/Game/Scripts/Enemy/EnemyAI.cs`                     | Máquina de estados: decide quién escribe la dirección cada frame (chase, patrol, crumbs, reaction branches) |
| `Assets/Game/Scripts/Enemy/EnemyReactionChart.cs`          | Reaction: calcula qué reacción quiere (Hold / StepBack / Press...), no mueve directamente                   |
| `Assets/Game/Scripts/Enemy/EnemyCombatController.cs`       | Solo `motor.Stop()` / `suppressLocomotion`                                                                  |
| `Assets/Game/Scripts/Enemy/EnemyRangedCombatController.cs` | Solo `motor.Stop()`                                                                                         |
| `Assets/Game/Scripts/Enemy/EnemyHealth.cs`                 | Solo `motor.Stop()` al morir                                                                                |
| `Assets/Game/Scripts/Enemy/EnemyPatrol.cs`                 | Patrol vía `EnemyNavigation.TrySteer`                                                                       |
| `Assets/Game/Scripts/Enemy/EnemyNavigationDebug.cs`        | Debug visual existente, sin conectar (ver sección 7)                                                        |
| `Assets/Game/Scripts/Editor/EnemyNavMeshBakeUtility.cs`    | Utilidad de bake alternativa (ver hallazgo 8)                                                               |
| `ProjectSettings/NavMeshAreas.asset`                       | Definición del agente Humanoid y áreas                                                                      |
| `Assets/Game/Scenes/Valcyr_B1_Final.unity`                 | NavMesh Surface, layers de colliders, NavMeshModifiers                                                      |

Nota: no existe un archivo `EnemyReaction.cs`; la reacción vive en `EnemyReactionChart.cs` y la ejecuta `EnemyAI`.

---

## 3. Quién controla realmente el desplazamiento

Conclusión: **solo `EnemyMotor` mueve el cuerpo.** El `NavMeshAgent` nunca mueve el Transform.

Evidencia en `EnemyMotor.cs`:

- `Awake`: `agent.updatePosition = false` y `agent.updateRotation = false`. El agente no aplica su posición/rotación interna al Transform.
- `LateUpdate`: sincroniza al agente con el cuerpo:

```csharp
agent.speed = GetActiveSpeed();
if (agent.isOnNavMesh)
    agent.nextPosition = transform.position;
```

- `Move()` (llamado desde `Update`): es la única llamada de desplazamiento físico:

```csharp
Vector3 finalMove = moveDirection * GetActiveSpeed();
finalMove.y = verticalVelocity.y;
controller.Move(finalMove * EnemyClock.deltaTime);
```

- `Awake` deja el agente deshabilitado (`agent.enabled = false`) para evitar el error "Failed to create agent" si no hay NavMesh; `Start` lo habilita solo si `SceneHasNavMesh()` (existe al menos un vértice en la triangulación del NavMesh cargado).

Orden de ejecución relevante (`[DefaultExecutionOrder]`):

- `EnemyMotor`: `-100`
- `EnemyAI`: `-50`

Secuencia por frame:

1. `EnemyMotor.Update` mueve la cápsula usando la dirección escrita por `EnemyAI` **el frame anterior**.
2. `EnemyAI.Update` calcula el nuevo steering y escribe `moveDirection` (aplica el frame siguiente).
3. `EnemyMotor.LateUpdate` fija `agent.speed`, `agent.nextPosition = transform.position` y las rotaciones de hitstun/knockback.

Hay un retraso de un frame entre decisión y movimiento, ya asumido en comentarios del propio código (p. ej. `activeSpeedOverride`). No es la causa del scraping, pero explica micro-desfasajes de velocidad/dirección.

### Discrepancia agente vs. cuerpo

- El agente tiene su posición "interna" sincronizada cada `LateUpdate` vía `nextPosition = transform.position`.
- Si la cápsula queda pegada a un muro (fuera del área caminable erosionada del NavMesh), Unity recoloca al agente sobre el NavMesh más cercano. El cuerpo físico puede estar unos centímetros fuera de esa superficie.
- Como la dirección se calcula hacia esquinas del path (ver hallazgo 1), el cuerpo va a buscar un punto que está pegado al borde erosionado del muro, no un punto con margen para la cápsula física completa.

---

## 4. Jerarquía Reaction / Navigation y escritores de movimiento

En `EnemyAI.Update` hay **un solo escritor de locomoción por frame**: cada rama hace `return`.

Orden de prioridad (simplificado):

1. `patrolOnly` → `TickPatrolOnly`
2. Hold por evento → `TickEventCombatHold`
3. Alert (spotting) → durante alert no camina (salvo opening rush), `motor.Stop()`
4. Attack lock (melee/ranged con `LockMovementDuringAttack`) → `motor.Stop()`
5. Defend → `HoldDefendFacing()` (sin locomoción)
6. `reactions.Tick()` — la Reaction Chart actualiza sus deseos (Hold / StepBack / Press...)
7. Quiere defenderse → `StartDefense()`
8. Enemigos `Fixed` → `motor.Stop()` + solo rotan
9. **Persecución / navegación** (cuando no ganó ninguna rama anterior):
   - breadcrumbs tras perder detección (`TickLostDetectBreadcrumbPursue`)
   - trail de last-seen (`TickFollowLastSeenTrail`)
   - retorno a patrol por trail / leash (`TickReturnToPatrol`)
   - patrol (`patrol.Tick`)
   - combate en rango: opening rush, Hold → `LooseStrafe`, StepBack → `TrySteer` hacia atrás, strafe en órbita → `LooseStrafe`
   - approach principal → `ApproachChaseTarget` → `EnemyNavigation.TrySteer`

Otros escritores de `motor`:

- `EnemyCombatController`, `EnemyRangedCombatController`, `EnemyHealth`: solo `Stop()` y `suppressLocomotion`.
- `EnemyPatrol.Tick`: solo llamado desde la rama patrol de `EnemyAI`.
- `LooseStrafe` usa `SetMoveAndFacing` + `ResetPath` (comportamiento de combate, fuera del alcance de esta corrección).

Revisiones puntuales:

- `agent.updatePosition = false` ✔ (el agente no mueve el Transform)
- `agent.updateRotation = false` ✔ (la rotación la maneja `EnemyMotor.RotateToward`)
- `agent.nextPosition` se asigna en `LateUpdate` ✔ (sincronización correcta en principio)
- `agent.desiredVelocity` **casi nunca se usa**: el bloque de corners retorna antes (ver hallazgo 1).
- Mover `agent.ResetPath()` ocurre en parar/strafe/hold; no compite con el motor.

Conclusión de esta sección: **no hay dos sistemas moviendo el Transform a la vez.** El problema no es una pelea de escritores; es la ley de steering dentro de `EnemyNavigation`.

---

## 5. Hallazgos (causas del scraping)

### Hallazgo 1 — Se persigue la esquina del path, no la velocidad deseada del agente (causa principal)

En `EnemyNavigation.SteerAgentToward`:

```177:189:Assets/Game/Scripts/Enemy/EnemyNavigation.cs
        // Follow the next path corner when desiredVelocity is sleepy near walls.
        if (agent.hasPath && agent.path != null && agent.path.corners != null
            && agent.path.corners.Length >= 2)
        {
            Vector3 corner = NextCorner(selfPos, agent.path.corners);
            Vector3 toCorner = corner - selfPos;
            toCorner.y = 0f;
            if (toCorner.sqrMagnitude > 0.0004f)
            {
                moveDir = toCorner.normalized;
                return true;
            }
        }
```

- Si el path tiene 2 o más corners, **siempre** se devuelve la dirección hacia el corner actual. El fallback a `agent.desiredVelocity` de las líneas siguientes prácticamente no se ejecuta durante una persecución con giros.
- Consecuencias:
  - Pérdida total del suavizado/tratamiento de esquinas que hace el `NavMeshAgent` internamente (aceleración, evitación, anticipación de curva).
  - Movimiento en línea recta hasta el vértice exacto del path y giro brusco ahí.
  - La dirección cambia de golpe en cada esquina (posible jitter).

### Hallazgo 2 — La esquina del path está más cerca del muro que la cápsula física

Datos verificados:

| Dato                                                                       | Valor        | Fuente                                  |
| -------------------------------------------------------------------------- | ------------ | --------------------------------------- |
| `agentRadius` del bake Humanoid                                            | `0.2`        | `ProjectSettings/NavMeshAreas.asset:75` |
| `agentHeight` del bake Humanoid                                            | `0.91`       | `NavMeshAreas.asset:76`                 |
| `agentSlope` / `agentClimb`                                                | `45` / `0.9` | `NavMeshAreas.asset:77-78`              |
| `CharacterController.m_Radius` (Soldier-Melee, Soldier-Defender nominales) | `0.14`       | prefabs de enemigo                      |
| `CharacterController.m_SkinWidth`                                          | `0.08`       | prefabs de enemigo                      |
| Distancia de choque de la cápsula al muro (radio + skin)                   | `≈ 0.22 m`   | suma de los anteriores                  |

- El NavMesh se erosiona `0.2 m` desde los obstáculos. Las esquinas del path quedan aproximadamente a esa distancia de la geometría.
- La cápsula entra en contacto con el muro cuando su centro está a `≈0.22 m`.
- Resultado: en cada esquina en L, la cápsula **ya está tocando** la pared cuando intenta girar. El `CharacterController.Move` desliza el movimiento a lo largo de la pared hasta superarla. Visualmente: choca y "raspa" hasta dar la vuelta.
- El skin width de `0.08` es más del 50% del radio (`0.14`). Unity recomienda típicamente ~10% del radio. Es un agravante: la cápsula se siente "grande" cerca de paredes sin que el steering lo sepa.
- Nota: `EnemyMotor.Awake` recalcula el radio del agente en runtime:

```csharp
agent.radius = Mathf.Min(bodyRadius, bakedRadius);           // bodyRadius = controller.radius * escala; bakedRadius = 0.2
agent.height = Mathf.Max(agent.radius * 2f, Mathf.Min(bodyHeight, bakedRadius * 4f));
```

Para un Soldier-Melee a escala 1, `agent.radius` en runtime queda `0.14` y `agent.height` queda `0.56` nominalmente. Es decir: el agente "cree" que mide menos que el bake, y el steering manual ni siquiera lee ese radio.

### Hallazgo 3 — Avance de esquina solo por proximidad (0.12 m)

```330:340:Assets/Game/Scripts/Enemy/EnemyNavigation.cs
    static Vector3 NextCorner(Vector3 selfPos, Vector3[] corners)
    {
        for (int i = 1; i < corners.Length; i++)
        {
            Vector3 delta = corners[i] - selfPos;
            delta.y = 0f;
            if (delta.sqrMagnitude > 0.12f * 0.12f)
                return corners[i];
        }
        return corners[corners.Length - 1];
    }
```

- Solo se salta a la siguiente esquina cuando el enemigo está a menos de `0.12 m` de la actual.
- Si el choque/deslizamiento lo desvía, puede no entrar nunca en ese radio y seguir empujando contra la esquina.
- No valida si el tramo hacia la esquina siguiente ya es transitable (NavMesh libre y cápsula libre). El algoritmo correcto adelanta la esquina en cuanto **todo el segmento** (NavMesh + cápsula) está libre, no al llegar al vértice.

### Hallazgo 4 — Frecuencia de actualización del path

```10:11:Assets/Game/Scripts/Enemy/EnemyNavigation.cs
    const float RepathSqr = 0.25f;
```

En `SteerAgentToward`: solo se llama `SetDestination(goal)` si no hay path, si es inválido, o si el destino se movió más de `sqrt(0.25) = 0.5 m` desde el anterior.

- Correcto para perseguir (recalcula cuando el jugador se mueve).
- Interacción con scraping: en la esquina, el destino ya está fijado; el path no "siente" el contacto físico. Nada corrige la trayectoria cuando la cápsula roza la pared.
- `SampleReachableFrom` (llamado antes de `TrySteer` en `ApproachChaseTarget`) prueba hasta 4 radios de muestreo (`0.45 / 0.9 / 1.6 / 2.5`) y por candidato calcula un path completo (`PathLength` → `NavMesh.CalculatePath`). Es costo de CPU por enemigo/frame, no causa scraping, pero debe tenerse en cuenta si se agregan más chequeos por frame.

### Hallazgo 5 — Fallback sin NavMesh: steering directo con sondas

Si `HasAgent(motor)` es falso (agente deshabilitado, no está sobre el NavMesh, o no hay bake cargado), `TrySteer` cae a `TryUnblockedDir`: dirección directa al objetivo con raycasts cada `30°` alrededor, usando el radio de la cápsula + `0.08` como cuerpo y una sonda de `0.45–0.65 m`.

- Este fallback también raspa por diseño (busca una dirección no bloqueada, no una trayectoria con margen).
- `ApproachChaseTarget` usa este camino si no hay agente, si `SampleReachableFrom` falla, o en escenas sin bake.
- Relevancia: cualquier zona donde el bake no exista (ver hallazgo 6) termina en este modo y el síntoma se siente igual o peor.

### Hallazgo 6 — El NavMesh Surface solo incluye el layer Default; hay geometría de nivel fuera

Configuración del `NavMesh Surface` en `Valcyr_B1_Final.unity` (alrededor de la línea 246210):

- `m_CollectObjects: 0` → **All**
- `m_LayerMask.m_Bits: 1` → **solo layer 0 (Default)**
- `m_UseGeometry: 1` → **Physics Colliders**
- `m_DefaultArea: 0` → Walkable
- `m_IgnoreNavMeshAgent: 1`, `m_IgnoreNavMeshObstacle: 1`
- `m_VoxelSize: 0.05` (override), `m_MinRegionArea: 0.5`
- `m_AgentTypeID: 0` (Humanoid)

Colliders de escena relevantes encontrados **fuera** del layer Default (conteo sobre GameObjects de escena; los colliders hijos de PrefabInstances no se contaron):

- `ROOMS/CentralRoom/Colliders/Slope Collider` — layer `Walkable (3)`: **fuera del bake**
- `ROOMS/CentralRoom/Colliders/Collider` (fileID 463527387526) — layer `Walkable (3)`: **fuera del bake**
- `ROOMS/CentralRoom/Colliders/WallSouth` — layer `Enemy (7)`: **fuera del bake** (el path puede cruzar este muro físicamente)
- `ROOMS/CentralRoom/Colliders/ColliderStairs` — layer `CameraTransparent (8)`: **fuera del bake**
- `HALLWAYS/MantainanceHallway/Colliders/Secret Hallway Collider` — layer `Walkable (3)`: **fuera del bake**

Y a la inversa: hay colliders de piso en layer `Walkable` (decenas) que tampoco entran al bake con esta máscara; el piso caminable del NavMesh depende de los colliders en `Default`. Hay layers de carpetas completas (p. ej. varias carpetas de `CentralRoom`/`ElevatorRoom`) fijadas en `Enemy (7)`, aunque el layer por carpeta **no** se hereda: lo que manda es el layer de cada GameObject que tiene el collider.

Contexto reciente (22-dic-2026): se agregaron `NavMeshModifier` (`Not Walkable`, `ApplyToChildren`) en las carpetas no-Floor bajo `ENVIRONMENT`, salteando los objetos ya en layer `Walkable`. Eso no cambia el steering en runtime; solo afecta al bake. **Pendiente de validación en Editor:** confirmar que con la máscara `Default` el azul resultante cubre pisos/rampas esperados y que no cruza los muros citados arriba.

### Hallazgo 7 — No hay NavMesh Obstacles (y no hacen falta)

- El Surface tiene `Ignore NavMesh Obstacle = 1`, así que hoy un `NavMesh Obstacle` ni siquiera participaría del bake.
- Para paredes estáticas, `NavMesh Obstacle` con carve es costo de runtime innecesario y deja el mismo margen que el bake.
- Sin carve, el path cruza la pared y solo hay evitación local al acercarse: rasparía más.
- Conclusión: no se recomienda obstaculizar las paredes. La corrección va en el steering.

### Hallazgo 8 — Hay dos rutas de bake con configuraciones distintas en el proyecto

`EnemyNavMeshBakeUtility.ConfigureForEnemyBake` fuerza en cada bake:

- `collectObjects = CollectObjects.All`
- `layerMask = ~0` (Everything)
- `useGeometry = NavMeshCollectGeometry.RenderMeshes`
- `voxelSize = max(0.03, agentRadius / 5)`

Esto **difiere** del Surface de la escena (`Physics Colliders`, solo `Default`, voxel `0.05`). Si se bakea con el menú de la utilidad, el NavMesh resultante no es el mismo que bakeando desde el Inspector del Surface. Debe elegirse una sola ruta y dejarla consistente antes de validar cualquier cambio de steering, o el diagnóstico se contamina.

---

## 6. Inventario de radios y dimensiones

| Elemento                                       | Valor                                                              | Observación                                         |
| ---------------------------------------------- | ------------------------------------------------------------------ | --------------------------------------------------- |
| Bake Humanoid `agentRadius`                    | `0.20`                                                             | `NavMeshAreas.asset`                                |
| Bake Humanoid `agentHeight`                    | `0.91`                                                             | `NavMeshAreas.asset`                                |
| Bake Humanoid `cellSize`                       | `0.1667`                                                           | El Surface sobreescribe voxel a `0.05`              |
| Surface VoxelSize                              | `0.05`                                                             | Sin relación directa con `cellSize` del setting     |
| `CharacterController` nominal (Melee/Defender) | radio `0.14`, alto `0.5`, skin `0.08`, step `0.3`, slopeLimit `45` | Escala 1; el radio efectivo escala con `lossyScale` |
| `NavMeshAgent` en prefabs (soldados)           | radio `0.14`, alto `0.6`                                           | `EnemyMotor.Awake` lo recalcula en runtime          |
| Distancia centro→muro al contacto              | `≈0.22` (escala 1)                                                 | `0.14 + 0.08`                                       |
| Margen del NavMesh al muro                     | `≈0.20`                                                            | `agentRadius` del bake                              |

Lectura: el margen del path (0.20) es **menor** que la distancia de contacto de la cápsula (0.22). Incluso con un steering perfecto hacia corners, el enemigo roza. Por eso la corrección no debe ser "subir el radio del bake a lo bruto" (cerraría puertas y pasillos), sino: (a) no llevar al enemigo hasta el vértice pegado al muro — anticipar y suavizar la curva con chequeos de cápsula, y (b) opcionalmente reducir el skin width sobredimensionado con justificación por prefab.

---

## 7. Estado del debug visual

Ya existe `Assets/Game/Scripts/Enemy/EnemyNavigationDebug.cs`:

- Registra contactos laterales vía `OnControllerColliderHit` (ignora contactos con normal hacia arriba, i.e. pisos/rampas).
- Dibuja (Gizmos, solo si el componente está agregado al enemigo y `showDebug` está activo):
  - Path completo (azul) y sus corners.
  - Corner actual (amarillo).
  - Steering target (magenta) y línea enemigo→target.
  - Dirección pedida al motor (`motor.MoveIntent`, verde).
  - Velocidad física real del `CharacterController` (roja).
  - `agent.desiredVelocity` (cyan).
  - `agent.nextPosition` (naranja): posición interna/asociada del agente vs. cuerpo.
  - Puntos de contacto con paredes (rojo) con memoria temporal configurable.
  - Label en Editor: contactos/segundo, drift agente↔cuerpo, índice de corner.

**Pero está desconectado:**

- `EnemyNavigation` nunca llama a `RecordSteer(...)`. Sin esa llamada, path, corner y steering target nunca se dibujan (solo se verían velocidades y contactos).
- El archivo está **sin rastrear en git** y **sin `.meta`** (Unity aún no lo importó en el estado auditado). No está agregado a ningún prefab/escena de forma verificable.
- `RecordSteer` recibe `(pathCorners, index, target, dir)`: la firma ya anticipa el diseño deseado (corner index explícito), pero hoy `NextCorner` no expone índice, solo el punto.

El debug es el paso correcto antes de tocar comportamiento: permite ver si el path es correcto y el movimiento físico se desvía de él, esquina por esquina.

---

## 8. Diagnóstico causal (cadena del scraping)

1. El jugador dobla en L y el path calculado tiene una esquina pegada al muro interior (margen `0.20`).
2. `SteerAgentToward` ignora `desiredVelocity` y devuelve la dirección recta hacia esa esquina.
3. La cápsula (contacto a `0.22`) llega a la esquina ya tocando la pared.
4. `CharacterController.Move` no puede penetrar: desliza el desplazamiento a lo largo de la pared → raspado visible hasta superar el vértice.
5. `NextCorner` recién cambia de objetivo a `<0.12 m` del vértice; si el deslizamiento lo mantiene fuera de ese radio, el enemigo sigue empujando contra la esquina.
6. En zonas sin bake válido por layers (hallazgo 6), además, el path puede ni siquiera respetar el muro: el agente cruza y el cuerpo raspa o se atora igual.
7. El `NavMeshAgent` interno queda recolocado sobre el NavMesh (`nextPosition` sincronizado desde el cuerpo en `LateUpdate`), de modo que el sistema "cree" que va por el path aunque físicamente vaya raspando.

En una frase: **el plan es correcto, la ejecución local hacia vértices pegados a los muros es el problema.**

---

## 9. Propuesta de corrección mínima (NO implementada aún)

Todo dentro de `EnemyNavigation.SteerAgentToward`. Sin tocar `EnemyAI`, Reaction, combate ni prefabs.

### Paso 0 — Conectar el debug (sin cambiar comportamiento)

- En la rama de corners de `SteerAgentToward`, llamar a `EnemyNavigationDebug.For(motor).RecordSteer(...)` con el path, el índice de corner usado y la dirección devuelta.
- `NextCorner` debe devolver también el índice (o iterarse en `SteerAgentToward` directamente).
- Agregar el componente a un enemigo de prueba, reproducir una vuelta en L y registrar: path vs. velocidad real vs. contactos.

### Paso 1 — Corner más lejano validado (reemplaza el umbral de proximidad)

- Desde la posición del enemigo, recorrer los corners del path de adelante hacia atrás.
- Un corner candidato es válido solo si:
  - `NavMesh.Raycast(posActual, corner, out hit, NavMesh.AllAreas)` no golpea nada (el segmento es NavMesh-válido), **y**
  - un `Physics.CapsuleCast` (o `CharacterController`-compatible cast) en ese segmento, usando radio físico real (`controller.radius * escala + skinWidth` con un pequeño margen) y altura de media altura del cuerpo, no golpea geometría de nivel (excluir triggers; excluir self; idealmente excluir pisos o exigir normal no-perpendicular).
- Se elige el corner **más lejano** que cumpla ambas validaciones. Esto permite "cortar la esquina" solo cuando la cápsula realmente cabe, nunca atravesando paredes.
- Si ningún corner lejano valida, se usa el primer corner (comportamiento actual) y, si además la cápsula está bloqueada en esa dirección, se devuelve `false` (stop) en vez de empujar contra el muro.

### Paso 2 — Separación del objetivo respecto al muro cuando el corner no valida con cápsula

- Si el corner elegido pasa NavMesh pero la cápsula lo roza (distancia muro − radio físico < radio bake), desplazar el punto objetivo hacia el interior del pasillo a lo largo de la bisectriz de la curva, solo lo necesario para que la cápsula quepa. Alternativa más simple y robusta: usar `desiredVelocity` como dirección base (ver paso 3) y dejar el corner validado como guía.

### Paso 3 — Usar `desiredVelocity` como dirección principal suavizada

- Invertir la prioridad actual: primero `agent.desiredVelocity` (ya trae aceleración/anticipación del agente), validado contra cápsula; corners solo como fallback cuando `desiredVelocity` es ~0 (p. ej. al inicio del path o tras `ResetPath`).
- Esto en primer lugar porque el agente ya resuelve esquinas sin llevar el cuerpo al vértice exacto — siempre que su posición interna (`nextPosition`) esté sincronizada con el cuerpo, cosa que `EnemyMotor.LateUpdate` ya hace.
- Limitar el cambio de dirección por frame (slerp con tope angular o lerp de vectores) solo si el paso 1+3 aún muestra jitter. No introducir suavizado ciego que recorte esquinas: el `CapsuleCast` del paso 1 es la garantía anti-corte.

### Paso 4 — Higiene de bake (escena, sin código)

- Decidir layers del bake: o el Surface incluye los layers que realmente tienen geometría de nivel (`Default` + `Walkable` para pisos/rampas, `Enemy` para equipamiento de cuartos), o se normalizan los colliders fuera de lugar.
- Mínimo: mover `WallSouth` (CentralRoom/Colliders) y `ColliderStairs` a un layer incluido en el bake, y decidir si `Slope Collider` / `Secret Hallway Collider` en `Walkable` deben hornearse (piso) o no.
- Unificar la ruta de bake: o se usa el Surface del Inspector o la utilidad `EnemyNavMeshBakeUtility`, no ambas con configuraciones distintas.
- Verificar visualmente tras el bake: azul continuo por los pasillos, sin azul sobre paredes/techos, sin huecos en rampas.

### Paso 5 — Skin width (solo si el debug lo confirma)

- Si con el steering corregido aún hay contacto a `0.22` en pasillos anchos, bajar `SkinWidth` de `0.08` a un valor proporcional al radio (~`0.02`) en el/los prefab(s) afectados, justificándolo por prefab. No hacer barrido global.

### Qué NO se propone

- No subir masivamente `agentRadius` del bake.
- No poner `NavMesh Obstacle` en paredes estáticas.
- No mover el Transform desde el agente (`updatePosition` sigue en `false`).
- No tocar Reaction, ataque, bloqueo, strafe, hurt ni dash.

---

## 10. Restricciones y criterios de aceptación

Restricciones (del solicitante, se mantienen):

- Reaction tiene prioridad jerárquica sobre Navigation (ya se cumple en `EnemyAI.Update`).
- Navigation no debe sobrescribir acciones de Reaction (la corrección queda dentro de `SteerAgentToward`, que solo se llama cuando Navigation ya tiene la autoridad).
- `EnemyMotor` sigue siendo el único que ejecuta el desplazamiento físico.
- Capas de arquitectura intactas: nada de segundo sistema de movimiento compitiendo con `EnemyMotor`.

Criterios de aceptación:

- El enemigo rodea esquinas en L sin contacto lateral sostenido (0 contactos de lado en el debug durante el giro).
- Persigue al jugador en pasillos estrechos sin atorarse ni abrir rutas imposibles.
- Mantiene separación física razonable de obstáculos (sin quedar pegado al muro en rectas).
- Nunca atraviesa paredes al anticipar una curva (garantía del `CapsuleCast`).
- Sin jitter ni cambios bruscos de dirección.
- Comportamiento de combate sin cambios (strafe/hold/step-back/ataque/defensa).
- Sin regresiones en la jerarquía de Reaction (Hold y StepBack siguen ganando a la persecución).

---

## 11. Verificaciones pendientes en el Editor (antes/después)

1. Abrir la escena y confirmar la configuración real del `NavMesh Surface` (máscara de layers) y re-hornear con **un solo** método; revisar el azul en: pasillos en L, `CentralRoom` (WallSouth), `ColliderStairs`, rampa `Slope Collider` y `Secret Hallway Collider`.
2. Agregar `EnemyNavigationDebug` a un enemigo de prueba (tras conectar `RecordSteer`) y capturar una vuelta en L: comparar path (azul), corner (amarillo), velocidad pedida (verde), velocidad real (roja), `desiredVelocity` (cyan), `nextPosition` (naranja) y contactos (rojo).
3. Medir el drift agente↔cuerpo en la esquina: si es ~0, la discrepancia interna no es el problema; si crece, revisar el momento de sincronización.
4. Confirmar el `SkinWidth` y radio efectivos del prefab instanciado en escena (incluida escala), no solo los del asset.
5. Confirmar que los `NavMeshModifier` agregados en carpetas layer `Enemy` aplican efectivamente a sus hijos en `Default` durante el bake (el azul no debe aparecer sobre props/paredes).

---

_Fin de la auditoría. La implementación de la corrección queda para el paso siguiente: primero debug (paso 0), después steering validado (pasos 1–3), higiene de bake (paso 4)._
