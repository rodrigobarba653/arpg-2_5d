# Tears of Mathra (TOM)

Action RPG 2.5D top-down: sprites 2D de 8 direcciones sobre escenarios 3D. Unity 6000.4.9f1, URP 17.4, PC (desarrollo en macOS Apple Silicon y Windows). Proyecto en curso, con varios desarrolladores.

## Documentación

| Tema | Documento |
|---|---|
| Visión, escenas, estado | [Docs/GAME_OVERVIEW.md](Docs/GAME_OVERVIEW.md) |
| Arquitectura y dependencias | [Docs/ARCHITECTURE.md](Docs/ARCHITECTURE.md) |
| Sistemas de gameplay | [Docs/GAMEPLAY_SYSTEMS.md](Docs/GAMEPLAY_SYSTEMS.md) |
| IA de enemigos (leer antes de tocar `Enemy/`) | [Docs/ENEMY_AI.md](Docs/ENEMY_AI.md) |
| Narrativa | [Docs/NARRATIVE.md](Docs/NARRATIVE.md) |
| Problemas y decisiones pendientes | [Docs/KNOWN_ISSUES.md](Docs/KNOWN_ISSUES.md) |
| Eventos (authoring) | [EVENT_RUNNER_AUTHORING_GUIDE.md](Assets/Game/Scripts/Events/EVENT_RUNNER_AUTHORING_GUIDE.md) |
| Diálogos (authoring) | [DIALOGUE_AUTHORING_EDITOR.md](Assets/Game/Scripts/Dialogue/DIALOGUE_AUTHORING_EDITOR.md) |
| Flujo de Git del equipo | [README.md](README.md) |

## Dónde está cada cosa

- `Assets/Game/`: contenido propio. Código en `Assets/Game/Scripts/`.
- `Assets/Mathra/`, `Assets/ROQUE_*`: módulos propios fuera de `Game` (VenomRoach, paredes y rejas rompibles).
- `Assets/Third Party/`, `Assets/_Plugins/`: assets importados. No modificar sin necesidad.
- Escena principal de trabajo: `Assets/Game/Scenes/Valcyr_B1_Final.unity`.

## Requiere autorización explícita

- Commits, pushes, merges, resets o revertir cambios ajenos.
- Refactors masivos, eliminar archivos, cambiar la versión de Unity o los paquetes.
- Inventar o modificar elementos narrativos.
- Cambiar configuración global (ProjectSettings) para resolver un problema local.

## Reglas técnicas

- Identificar dependencias y posibles regresiones antes de modificar un sistema.
- Preservar GUIDs, `.meta` y referencias serializadas. No renombrar campos serializados sin `FormerlySerializedAs`.
- No romper prefabs, escenas ni Animator Controllers. Las escenas y prefabs van en Git LFS y no se pueden mezclar: avisar antes de editarlos.
- Resolver la causa de raíz; no duplicar lógica ni reinventar sistemas que funcionan.
- Código y nombres técnicos en inglés. Diagnósticos y explicaciones en español.
- Ignorar `Library/`, `Temp/` y `Logs/` salvo para un diagnóstico específico.

## Invariantes de enemigos

- Reaction tiene prioridad sobre la persecución normal dentro de su rango.
- Una sola rama de `EnemyAI.Update` decide la locomoción en cada frame.
- `NavMeshAgent` calcula la ruta y nunca mueve el Transform (`updatePosition = false`).
- Usar `EnemyClock` (no `Time`) en lógica de enemigos, para respetar el hit stop.

## Verificación

No hay tests automatizados. Compilar no demuestra que el comportamiento funcione: indicar siempre qué se probó en Play Mode y qué no.
