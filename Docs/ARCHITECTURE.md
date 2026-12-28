# Arquitectura

> Auditoría: 2026-12-23. Todo lo descrito está verificado en código salvo que se indique lo contrario.

## Mapa

```
TitleScreen / PlayTestBootstrap
  └─ PartyRoot ── Party (miembro activo) ── PersistentPlayer.Instance
  └─ SaveManager ── SaveSystem (JSON) ── WorldState / PickupRegistry / Inventory / Wallet

Input System ─► PlayerMotor, PlayerCombatController, PlayerJump, MagicCastInput
                    │ MeleeHitbox / hechizos
                    ▼
               EnemyHealth ◄──► EnemyAI ─► EnemyNavigation ─► NavMeshAgent
                                   │            │
                  EnemyReactionChart            └─► EnemyMotor ─► CharacterController
                          ▲
              PlayerIntentSignals (lee al jugador)

EventRunner ─► EventAction[] ─► cámara, diálogo, personajes, puertas, recompensas, flags
     └─ GameplayLock (bloquea input, interacción, menú, magia y cambio de personaje)

DialogueService ─► DialogueSession ─► DialogueUIController
CameraDirector ─► Cinemachine
```

## Módulos (`Assets/Game/Scripts/`)

| Carpeta | Responsabilidad |
|---|---|
| `Player/` | Movimiento, combate, salud, nado, escalada, billboard, estados |
| `Enemy/` | IA, navegación, reacciones, combate. Ver [ENEMY_AI.md](ENEMY_AI.md) |
| `Party/` | Personaje activo, intercambio, arranque de pruebas |
| `Events/` | `EventRunner`, acciones, condiciones, `WorldState`, `GameplayLock` |
| `Dialogue/` | Datos, runtime, presentación y NPCs |
| `Camera/` | Planos dirigidos, seguimiento, transparencia de obstáculos |
| `Characters/` | NPCs narrativos sin IA de combate |
| `LevelDesign/` | Puertas, escaleras, trampas, objetos móviles, teletransporte |
| `Items/`, `Magic/`, `Save/`, `UI/`, `Audio/`, `Rendering/` | Según su nombre |
| `Editor/` | Herramientas del menú `Tools/ARPG` |

## Patrones

- **Singletons persistentes** (`DontDestroyOnLoad`): `PartyRoot`, `SaveManager`, `AudioManager`, `DialogueService`, `MenuManager`, `HitStopperManager`, `GameState`.
- **Estado global estático:** `WorldState`, `PickupRegistry`, `GameplayLock`, `GamePause`, `Party`, `EnemySurroundGroup`. New Game debe limpiarlo; `SaveManager.StartNewGame` y `PlayTestBootstrapKickstarter` repiten esa limpieza.
- **Party:** Jyn y Ax permanecen activos. El que no se controla queda oculto e inactivo en lógica y sigue la posición del otro.
- **Datos en ScriptableObjects:** personajes, objetos, armas, hechizos, diálogos.
- **Acciones de eventos:** `[SerializeReference]`. Renombrar o mover una clase de acción rompe los eventos guardados.
- **Ensamblado único:** todo el código de `Assets/Game` compila en `Assembly-CSharp`, sin `.asmdef` ni namespaces en `Scripts/`.

## Tiempo

| Mecanismo | Uso |
|---|---|
| `GamePause` | Pausa de menús; controla `Time.timeScale` |
| `GameplayLock` | Bloqueo por canales con varios dueños; no toca `timeScale` |
| `EnemyClock` / `HitStopperManager` | Reloj de enemigos que se detiene en hit stop |

## Orden de ejecución

| Orden | Script |
|---|---|
| -1000 | `HitStopperManager` |
| -500 / -400 | `FlagDrivenActive` / `MovableObject` |
| -100 | `EnemyMotor` |
| -50 | `EnemyAI`, `DialogueService` |
| 0 | Resto, incluidos los controladores de combate |
| 50 | `DirectionalShootPoint` |
| 9990 a 10002 | `FeetBodyBootstrap`, `BillboardToCamera`, `WeaponPerspectiveAlignment`, `FeetBodyMirror` |
| 10003 / 10004 | `SpriteEyePoint` / `PixelChargeVfx`: el disparo de los robots sigue al sprite ya colocado |

`EnemyMotor` se ejecuta antes que `EnemyAI`: el cuerpo aplica la decisión del frame anterior.

## Layers

`3 Walkable` · `4 Water` · `6 Player` · `7 Enemy` · `8 CameraTransparent` · `9 Prompt` · `10 Player2` · `11 Ceiling`

La matriz de colisiones tiene todas las parejas activas. `Walkable` y `Ceiling` se añadieron en `60d146d3`.

## Guardado

Tres slots JSON en `persistentDataPath/saves`. Incluye escena, posición, party, inventario, equipo, magia, pickups, flags y eventos completados. `saveVersion` vale 1.
