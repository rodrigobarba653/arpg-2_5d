# Sistemas de gameplay

> Auditoría: 2026-12-23. Rutas relativas a `Assets/Game/Scripts/`. "Implementado" significa que existe en código, no que se haya probado en Play Mode.

## Jugador

| Sistema | Scripts | Notas |
|---|---|---|
| Movimiento | `Player/PlayerMotor` | `CharacterController`; entrada ajustada a 8 direcciones |
| Combate | `Player/PlayerCombatController`, `MeleeHitbox` | Combo de 3, buffer, lunge por golpe, roll |
| Soft targeting | `Player/MeleeSoftTargeting` | Orienta el lunge existente; no añade otra fuerza |
| Salto | `Player/PlayerJump` | Usa la detección de suelo de `PlayerMotor` (`IsSupported`) |
| Nado | `Player/PlayerSwimming`, `PlayerWaterDetector` | Sustituye temporalmente velocidad y gravedad |
| Escalada | `Player/PlayerClimbing`, `LevelDesign/Ladder/` | Entrada y salida superior e inferior |
| Salud y estados | `Player/PlayerHealth`, `PlayerStatusEffects` | `Normal`, `Electrocute`, `SteamBurn` |
| Magia | `Magic/`, `Player/ThunderPunch` | 4 slots; Fireball (Ax), Thunder y Thunder Punch (Jyn) |
| Equipo | `Player/PlayerEquipment`, `Items/` | Arma y 3 piezas |
| Animación | `Player/TopDownAnimDriver` | `AxPlayer.controller`, `JynPlayer.controller` |

**Prioridad en `PlayerMotor.Move`:** knockback → roll → espera de lunge → lunge → movimiento de evento → control normal.

**Slopes:** el motor proyecta el movimiento sobre la rampa, ajusta la velocidad según la pendiente y pega el cuerpo al suelo. `PlayerMotor.ProbeGround` es el único sondeo de suelo del jugador.

**Caídas:** una caída sin salto menor a `Min Ledge Air Time For Landing` vuelve directo a caminar; una mayor usa la pose y el bloqueo de aterrizaje. El Rigidbody del jugador no debe usar `Interpolate`: pelea con el `CharacterController` y le quita velocidad según los FPS.

## Presentación 2.5D

- `BillboardToCamera`: mantiene el sprite vertical y compensa la deformación por perspectiva. Va en el hijo visual, nunca en la raíz física. Con la cámara casi horizontal (menos de 30° hacia abajo, completo desde 20°) sube el sprite para que el piso no tape los pies (`keepFeetAboveFloor`); funciona con cualquier cámara y no cambia la vista normal.
- `FeetBodyBootstrap` / `FeetBodyMirror`: segundo sprite para los pies.
- `SpriteLightingController`: iluminación de sprites.
- `CameraObstructionFade`: transparencia de objetos que tapan al jugador.

## Eventos y narrativa

- `EventRunner` ejecuta una lista ordenada de acciones. Inicio manual, por trigger, por cruce o por interacción.
- Si un evento se cancela no se marca como completado, pero **las acciones ya ejecutadas no se deshacen**.
- `EncounterKillGate` lanza eventos al derrotar un grupo de enemigos.
- `DialogueService`: el diálogo interactivo tiene prioridad sobre el ambiental.
- `CameraDirector` alterna dos cámaras virtuales sobre la cámara de juego.
- NPCs de historia: `ScriptedNpcMotor` + `AmbientNpc`. No usan `EnemyAI` ni NavMesh.

## Entorno

- Puertas (`SimpleDoor`, `DoorSwitch`, `PressurePlateDoor`), objetos móviles, cofres y `SceneTeleporter`.
- Trampas: `ElectricHazardCycle`, `SteamHazardCycle`, `PlayerDamageVolume`.
- Rompibles: `Assets/ROQUE_BreakableWall`, `Assets/ROQUE_BreakableGrid`. Jyn necesita `IndustrialWrist`; dañan los golpes 1 y 3. La reja se ve como vent por los dos lados y lleva una grieta con luz que indica que se rompe y crece con cada golpe (`Crack` en `ROQUE_BreakableGrid`); la grieta solo se ve en Play Mode.
- `NavMeshDynamicBlocker`: cierra el paso en el NavMesh mientras una puerta o pared bloquea.
- `PlayerProximityActivation`: activa contenido pesado solo cerca del jugador.

## Dependencias sensibles

| Si cambias… | Revisa… |
|---|---|
| `PlayerMotor` | Roll, lunge, nado, escalada, eventos, `CharacterPushApart` |
| `PlayerCombatController` | `PlayerIntentSignals`, que alimenta las reacciones enemigas |
| `MeleeHitbox` | Jugador y enemigos: ambos usan el mismo script |
| Parámetros del Animator | Drivers, controladores de combate y herramientas de `Editor/` |
| `EventAction` | Eventos serializados en escenas |
| `Party` / `PersistentPlayer` | IA enemiga, cámara, guardado, interacción |
