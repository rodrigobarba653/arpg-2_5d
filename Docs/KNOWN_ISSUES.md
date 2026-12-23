# Problemas conocidos y decisiones pendientes

> Auditoría estática: 2026-12-23. No se ejecutó Play Mode ni se midió rendimiento.
>
> **Confirmado:** el defecto se ve en código o datos. **Hipótesis:** causa plausible sin comprobar. **Reportado:** lo observó el equipo y falta reproducirlo.

## Enemigos

### E1. El cuerpo es más ancho que el margen del NavMesh — Confirmado (datos)
- Radio efectivo 0.49 (0.14 × escala 3.5) frente a un bake de 0.25. `EnemyMotor.Awake` además limita el radio del agente al del bake.
- La ruta puede pasar a 0.25 de una pared, donde el cuerpo no cabe sin rozarla.
- **Hipótesis fuerte:** es la causa principal del raspado y de los atascos en esquinas en L. La refactorización NavMesh-first no la corrige por sí sola.
- La altura tampoco coincide: 1.75 frente a 0.91.
- Aumentar el radio puede cerrar puertas y pasillos. Hay que medir anchos antes de decidir.

### E2. Refactorización NavMesh-first sin validar — Pendiente
Commiteada en `60d146d3`, sin push. Según su informe compila, pero no se ha probado en juego.

### E3. El rango de Reaction no coincide entre sistemas — Confirmado (código)
Entre el rango de detección y `disengageDistance`, Reaction puede sortear Hold o StepBack, pero `EnemyAI` sigue persiguiendo. Defend sí se ejecuta ahí. Hay que definir el rango oficial antes de corregirlo.

### E4. `CharacterPushApart` ignora la escala — Confirmado (código)
Usa `controller.radius` (0.14) sin multiplicar por la escala, y desactiva la colisión entre personajes. Los cuerpos pueden superponerse mucho antes de separarse.

### E5. La correa de patrulla no corta la persecución — Confirmado (código)
El tooltip de `patrolLeashRadius` dice que el enemigo abandona la persecución. El código solo la usa para el regreso y para volver a detectar.

### E6. Colliders de nivel en el layer `Enemy` — Confirmado (escena)
Quedan fuera del bake de Valcyr, por lo que una ruta puede atravesarlos:
- `B1 TrashRoom/…/WALL-CrawlingRobotsFightBlock` (inactivo al inicio)
- `ElevatorRoom/Colliders/Final Corridor Collider` y `(1)`
- `CentralHallway/Colliders/Collider`

### E7. Saltos entre plataformas — No implementado
No hay `NavMeshLink` ni lógica para recorrerlos.

### E8. VenomRoach está aislada — Confirmado (código)
No usa `EnemyHealth` ni `EnemyClock`, y no se encontró código del juego que llame a su `TakeDamage`. Probablemente el jugador no puede dañarla y el hit stop no la detiene.

## Jugador y presentación

| ID | Problema | Estado |
|---|---|---|
| P1 | Movimiento irregular en slopes y pose de caída trabada | Corregido y probado en un recorrido de prueba; falta confirmarlo en los slopes de Valcyr |
| P3 | `PlayerMotor.LockMovement` es un solo sí/no compartido por unos 10 sistemas | Confirmado (código). Un sistema puede soltar el bloqueo de otro |
| P2 | Orden visual en escaleras | Reportado. No se identificó la causa |

## Rendimiento

### R1. Configuración de calidad — Confirmado (datos)
- El único nivel se llama `Mobile` y tiene **Standalone en su lista de plataformas excluidas**, aunque es el predeterminado de Standalone.
- Usa `PC_RPAsset`, con render scale 0.8.
- `vSyncCount` es 0 y ningún script propio fija `targetFrameRate`.
- **Hipótesis:** la tasa de cuadros sin límite contribuye al stuttering y a las diferencias entre macOS y Windows. Requiere Profiler en ambos.

### R2. Peso de Valcyr
Unas 2500 instancias de prefab y 108 luces definidas en la escena. El coste real no se ha medido.

## Proyecto y contenido

| ID | Problema | Estado |
|---|---|---|
| G1 | New Game carga `TestLevel`, no Valcyr | Confirmado. ¿Intencional? |
| G2 | `companyName: DefaultCompany`, `productName: Test`. Cambiarlos mueve la carpeta de guardado | Confirmado |
| G3 | `BattleStart` y `BattleStart2` comparten `dialogueId` | Confirmado. El uso encontrado es para logs; impacto bajo |
| G4 | Diálogos provisionales con texto vulgar | Confirmado. Ver [NARRATIVE.md](NARRATIVE.md) |
| G5 | Sin tests automatizados | Confirmado |

## Repositorio

- **`60d146d3` está incompleto (confirmado):** la escena Valcyr commiteada usa `NavMeshDynamicBlocker` (11 veces) y `PlayerProximityActivation` (2), pero esos scripts no están versionados. En otro equipo aparecerán como *Missing Script*. Deben commitearse, con sus `.meta`, antes de hacer push.
- Tras `60d146d3` quedan sin commitear cambios de varios temas: stun de Jyn, vapor, paredes rompibles y scripts de nivel.
- `fix/navmesh-colliders` no tiene rama remota y va 9 commits por delante de `origin/dev`. `main` está muy atrasada respecto a `dev`.
- `Assets/_Recovery` contiene escenas de recuperación, dos de ellas versionadas.
- `.gitignore` tiene una línea `printf` pegada por error.
- `README.md` conserva una lista antigua de bugs y tareas.

## Decisiones pendientes

1. Rango oficial de Reaction (E3).
2. Cómo alinear cuerpo y NavMesh: radio del bake, tamaño del collider, tipos de agente por tamaño o ancho de pasillos (E1).
3. Si Flying-Robot debe volar de verdad.
4. Si VenomRoach se integra en la arquitectura común.
5. Si la correa de patrulla debe interrumpir la persecución.
6. FPS objetivo, hardware mínimo y política de VSync.
