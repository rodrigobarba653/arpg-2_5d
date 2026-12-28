# Visión general

> Auditoría: 2026-12-23, rama `fix/navmesh-colliders` con cambios sin commitear.
> **[V]** verificado en el repositorio · **[C]** contexto dado por el desarrollador · **[H]** hipótesis

## El juego

- **[C]** Action RPG comercial para PC, con estética retro-moderna inspirada en PS1/PS2 y fuerte carga filosófica. Ver [NARRATIVE.md](NARRATIVE.md).
- **[V]** Combate cuerpo a cuerpo con combo de 3 golpes, roll, salto, nado, escalada, magia, equipo por piezas e intercambio entre Jyn y Ax.

## Tecnología [V]

| Elemento | Valor |
|---|---|
| Unity | 6000.4.9f1 |
| URP / Shader Graph / VFX Graph | 17.4.0 |
| Cinemachine / Timeline | 3.1.6 / 1.8.12 |
| AI Navigation | 2.0.12 |
| Input System | 1.19.0 (`activeInputHandler: 2`, ambos sistemas activos) |
| ProBuilder | 6.0.9 |
| Color space | Linear |

`Assets` ocupa unos 14 GB, de los que 11 GB son `Third Party`. El código en `Assets/Game` suma unas 72 000 líneas.

## Escenas [V]

| Escena | En build | Contenido |
|---|---|---|
| `TitleScreen` | Sí | Menú principal, `PartyRoot`, `SaveManager`, Jyn y Ax |
| `TestLevel` | Sí | Pruebas. **Es el destino actual de New Game** |
| `NaveTest`, `EnvTestJungle` | Sí | Pruebas |
| `Valcyr_B1_Final` | Sí | Nivel principal en desarrollo: eventos, NavMesh, 32 enemigos y una VenomRoach |
| `Valcyr_B1_Intro` | Sí | Copia de `Valcyr_B1_Final` solo para el intro, sin enemigos ni otros eventos. Al ganar la primera pelea carga `Valcyr_B1_Final`, donde sigue `Event-Intro-Arrival`. Los cambios de escenario no pasan de una a otra |
| `BattleRing` | No | Arena de combate, sin NavMesh |
| `EventSystem_TestLab`, `UIKit_VisualTest` | No | Laboratorios |
| `AbandonedLab`, `Mapa` (249 MB), `EnvTest` | No | Entornos |

Las escenas jugables pueden probarse directamente si contienen `PlayTestBootstrap.prefab`, que crea la party, la UI y el guardado.

## Controles [V]

| Acción | Teclado | Gamepad |
|---|---|---|
| Mover | WASD / flechas | Stick izquierdo |
| Atacar | J | West |
| Roll | L | East |
| Saltar / interactuar | Espacio | South |
| Magia | R | RT |
| Cambiar personaje | Q | LT |

Los cuatro slots de hechizo usan los cuatro botones frontales. Fuente: `Assets/Game/Settings/PlayerControls.inputactions`.
