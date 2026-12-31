# Guía — EventRunner (authoring)

Documento canónico del Event System. Cómo armar cutscenes de gameplay con `EventRunner`. Sin Timeline al principio; Timeline es opcional al final.

Para diálogo: `Assets/Game/Scripts/Dialogue/DIALOGUE_AUTHORING_EDITOR.md` y **Tools → ARPG → Dialogue → Dialogue Editor**.

---

## 1. Qué es

`EventRunner` es la lista de pasos de un event:

- Corre **en orden** (uno tras otro).
- Puede tener un bloque **Parallel** (varios a la vez).
- Puede **pausar al jugador** (`Seize Player Control`).
- Al terminar bien → `Completed`. Si cancelás o falla → **no** marca Completed.

No es una ventana aparte. Es el **Inspector** del componente `EventRunner`.

---

## 2. Crear un event desde cero

1. Creá un GameObject vacío (o un trigger/volumen).
2. Add Component → **Event Runner**.
3. En el Inspector del EventRunner hay **dos controles distintos** (no son lo mismo):
   - **Execution Mode (Run Limit)** — cuántas veces puede _completar_ bien: **Once** o **Repeat**.
   - **Start Mode (How It Starts)** — qué dispara el intento: Manual / Trigger / Toggle Cross / Interact.
4. **Start Mode** (vive en el propio EventRunner):
   - **Manual Only** — solo Try Start / Kill Gate / código. **No** es interact del player.
   - **Trigger On Enter** — al caminar dentro del volumen (usa el Collider del mismo GO; Is Trigger).
   - **Trigger On Exit** — al salir del volumen.
   - **Toggle Cross** — cada cruce del plano dispara ON / OFF (collider fino + cooldown). Suele ir con **Repeat**.
   - **Interact** — pulsar Interact cerca con prompt ?/! (`WorldInteractable` + Interaction Point + radios). **Shape**: `Cylinder` (predeterminado; radio + **Height** total, mitad arriba y mitad abajo del punto) o `Sphere` (el radio también cuenta la altura). El gizmo dibuja la zona real. **Discovery Radius** en `0` = sin descubrimiento: nunca sale `?`, solo `!` dentro del radio de interacción.
   - **Interact Silent** — igual que Interact (punto + radios + tecla Interact) pero **sin** prompt.
   - **On Scene Start** — arranca solo cuando el nivel ya cargó y la party está lista. La pantalla está en negro hasta entonces: pon la primera toma y luego **Fade From Black**. Para saltarlo al probar, apaga el GameObject.
5. Completá:
   - **Event Id** — id estable (ej. `intro_pontiff`). Obligatorio si usás Persist Once.
   - **Seizes Player Control** — casi siempre ON en cutscenes. Detiene solo al jugador.
   - **Stops Enemies** — todos los enemigos se quedan quietos, sin detectar ni atacar, hasta que el event termina o se cancela. Es independiente de Seizes Player Control. Sus disparos en vuelo se desvanecen sin hacer daño (los hechizos del jugador no). Al terminar, vuelven a detectar al jugador desde cero.
   - **Persist Once** — solo con Once; guarda el Completed en WorldState (save).

---

## 3. Inspector — Actions

Seleccioná el GO → Inspector → sección **Actions**.

| Control      | Qué hace                                                                         |
| ------------ | -------------------------------------------------------------------------------- |
| **+** (Add)  | Menú por categoría: Camera, Characters, Dialogue, World, Flow, Rewards, Timeline |
| Arrastrar ↑↓ | Reordenar pasos                                                                  |
| Foldout      | Abrir/cerrar detalles del paso                                                   |
| **Ping**     | Resalta en Hierarchy el marker / personaje / director asignado                   |

Los pasos se numeran: `1. …`, `2. …`.

### Conditions (opcional)

Arriba de Actions. Todas deben pasar (AND) para que el event arranque (flags, “event completed”, etc.).

---

## 4. Acciones más usadas

| Acción                        | Uso típico                                                                                                |
| ----------------------------- | --------------------------------------------------------------------------------------------------------- |
| **Camera Shot**               | Corte o blend a un `CameraShotMarker` (Transition Cut / Blend)                                            |
| **Camera Move** | Lleva la cámara dirigida hasta un marker. **Through**: markers por los que pasa sin detenerse (solo planos Fixed). Requiere un Camera Shot antes. |
| **Camera Focus**              | Sin offset: follow gameplay al Target. Con offset: truck desde la **cámara** (X/Y/Z mundo), luego **sigue al Target** manteniendo ese encuadre. |
| **Gameplay Follow Offset**    | Cambia el FollowOffset de gameplay (Apply / Restore). No usa lease. En Toggle OFF también sirve Camera Restore (ahora restaura follow). |
| **Start Mode → Toggle Cross** | Plano fino + cooldown: 1er cruce = Actions (ON), 2º = Toggle OFF Actions. Preferí espesor ≤ 1. Al salir manda el lado por el que sale el jugador, y un cruce completo vuelve a aplicar las acciones aunque ya estuviera en ese estado. |
| **Camera Restore**            | Vuelve a gameplay: suelta lease (Shot/Focus) **y** restaura Gameplay Follow Offset si se aplicó. Blend 0 = cut. |
| **Move Character**            | Jugador o NPC. Destino: **World Position**, **Marker**, o **Relative Offset** (ej. X=2 desde donde está). Hold Until Event Ends (NPC) deja el patrol pausado hasta fin del event. Con **Jump During Move**, **Jump Fall Gravity** mayor a 1 hace que caiga más rápido de lo que sube (golpes pesados) y el paso espera a que toque el piso. Si el jugador está en un roll, ataque o empujón, el event lo termina (o espera, si no toma el control) en vez de cancelarse. Si el jugador no llega antes de **Timeout**, el event sigue desde donde está. |
| **Teleport** | Coloca al jugador, un NPC o un objeto en un marker, punto o personaje, sin caminar. **Snap To Ground** (encendido) apoya los pies en el piso aunque el destino flote; apágalo solo si debe aparecer en el aire. |
| **Face Character**            | Mira un punto sin caminar (mismo seize en NPCs ambient)                                                   |
| **Play Animation**            | Pose 2D. **Hold Until Event Ends** = se queda en la pose. **Play Once** = una vez y sigue. Sin crossfade. **Show Weapon** = deja visible el arma del jugador fuera de combate. |
| **Start Dialogue**            | Diálogo interactivo. **Lock World**: Use Asset / Stop World / Keep Moving. Espera a que termine por defecto. |
| **Wait**                      | Pausa en segundos                                                                                         |
| **Play Audio**                | SFX 2D / SFX 3D (en el runner) / **Voice** (canal stoppable). `Wait Until Finished` opcional. Voces de diálogo por línea van en el Dialogue Editor, no aquí. |
| **Stop Audio** | Corta un sonido que dejó sonando un **Play Audio** (SFX 2D con `Stop On Cancel`, o Voice con `Clip` vacío). Para cortarlo justo con la toma: dentro de **Parallel** con el Camera Shot y **On camera cut**. |
| **Play Music** | Cambia la música (en loop) y sigue. `Clip` vacío = la detiene. La música no se corta al cambiar de escena si el `LevelMusic` (AreaAudio) de la otra escena tiene el mismo clip y volumen; otro clip la reemplaza y uno vacío la detiene. |
| **Parallel**                  | Varios pasos a la vez (ver abajo)                                                                         |
| **Play Timeline**             | Cinemática Timeline (opcional)                                                                            |
| **Set / Clear Flag**          | WorldState                                                                                                |
| **Open / Close Door**         | Puertas                                                                                                   |
| **Move Object**               | Mueve un `MovableObject` (escalera, roca, puente…) Rest↔Active. Wait opcional. Persistencia en el componente. |
| **Enemy Alert** | Muestra el "!" de un enemigo durante el evento. Usalo con **Stops Enemies** activo. |
| **Engage Enemies** | Esos enemigos atacan al jugador a cualquier distancia, sin pausa de "!". Con **Stops Enemies**, arrancan al terminar el evento. **Player Combat Seconds** deja al jugador en guardia ese tiempo (0 = no lo cambia). |
| **Drop Pickup** | Suelta un pickup de la escena (inactivo, con `PickupDropMotion`) donde murió el último enemigo de un `EncounterKillGate`. Con `PickupAbsorb`, el jugador lo absorbe al entrar en el radio de su trigger. |
| **Menu Tutorial** | Enseña a equipar desde el menú, con cajas de diálogo y todo lo demás bloqueado. Un paso por pieza de arma o hechizo: el sistema busca solo cada botón (sección → personaje → slot → ítem). Textos con `{item}` y `{character}`; vacío = texto por defecto. El ítem ya debe estar en el inventario: antes usa **Grant Rewards** o **Grant Spell** con **Auto Equip** apagado. Al final cierra el menú y muestra el aviso (`Notice Text`). No va dentro de **Parallel**. |
| **Tutorial Image** | Tarjeta con una columna por movimiento (sprites en loop, nombre, tecla y botón). Pausa el mundo hasta Confirm. No va dentro de **Parallel**. |
| **Hide HUD** | Oculta el HUD del jugador hasta que el event termina. Los diálogos siguen visibles. |
| **Show Image** | Oscurece y desenfoca el juego como el menú y muestra delante un sprite (`Image`) o un prefab 3D girando (`Model`). No pausa ni espera: pon **Start Dialogue** después para hablar con la imagen abierta (líneas con aim `Screen` y brújula `South`) y **Hide Image** al final. Si el event termina o se cancela, se cierra sola. El aspecto se cambia en el prefab `Resources/ImageViewPanel`. |
| **Hide Image** | Cierra la imagen de **Show Image** y espera el fade. |
| **Set Active Character** | Pone a Ax o Jyn en control. Úsalo al inicio de events escritos para un solo personaje. |
| **Tint Character** | Multiplica el sprite por un color: negro = silueta en las sombras, blanco = normal. Con `Seconds` hace la transición. Si el event se cancela en ese paso, vuelve a normal. |
| **Dissolve Character** | Disuelve al personaje como cuando muere un enemigo (tinte blanco y dither) y al final lo desactiva. Para actores que mueren dentro del event; los enemigos reales ya lo hacen solos al morir. Suele ir después de una caída con Play Animation en `Hold`. |
| **Play VFX** | Crea un efecto (impacto, polvo, chispas) en un punto o en un personaje, con offset, dirección, escala y duración. No espera a que termine. |
| **Lock Door (event)** | Cierra puertas y el jugador no puede abrirlas de ninguna forma (peleas cerradas). **Open Door** de un event sí las mueve. No se guarda: suéltalas con `Locked` apagado. |
| **Load Scene** | Pasa a otra escena detrás de la pantalla de carga. El personaje, el inventario y los flags se conservan. Va al final del event, después de un **Fade To Black**. La escena debe estar en Build Settings. Para seguir la secuencia allá: un event con Start Mode **On Scene Start** y la condición **Event Is Completed** con el id de este. |
| **Move Object → Instant** | Coloca el objeto sin animarlo, para preparar el escenario antes de una toma. |

---

## 4b. Ambient NPC (patrol + EventRunner)

Prefab: `Assets/Game/Prefabs/NPC/NPC_Ambient.prefab` (skin Soldier, **sin** EnemyAI).

| Pieza | Rol |
| --- | --- |
| `ScriptedNpcMotor` | Move / Face / Play Animation del EventRunner |
| `AmbientNpc` | Patrulla waypoints mientras está libre; se pausa al seize |
| `NpcDialogueHost` | Ambient + interactive |

Move / Face / Play Animation hacen **Seize** → se corta la ruta y (opcional) `dialogue.available = false`. Al soltar → vuelve a patrullar y al diálogo.

Menú: **Tools → ARPG → Level Design → Create Ambient NPC Prefab**.

No uses Soldier/`EnemyAI` para NPCs de historia. Enemigos son otro stack.
Para revelar enemigos en cutscene (caen, sin atacar hasta que termine el event): Add → **World → Reveal Enemies** (targets + Hold Combat Until Event Ends).

---

## 5. Parallel + Start Delay

1. Add → **Flow → Parallel**.
2. Dentro del Parallel, **+** para hijos (Camera, Move, etc.).
3. En cada fila: **Delay (s)**.
   - `0` = arranca ya.
   - `0.5` = espera medio segundo y después corre esa acción.
4. El grupo **espera a que todos** terminen antes de seguir al siguiente paso del EventRunner.

Ejemplo:

```
Parallel
  ├── Camera Shot     Delay 0.0
  ├── Move Pontiff    Delay 0.5
  └── Move Jyn        Delay 1.5
```

No hace falta crear a mano un “DelayedStart”: el Delay del Inspector lo arma solo.

**Cut** (casilla junto a Delay): la acción arranca en el fotograma exacto en que corta el **Camera Shot** del mismo grupo. Úsala para teletransportar, girar o cambiar de pose a alguien sin que se vea en la toma anterior.
Los NPC con `ScriptedNpcMotor` no la necesitan para girar: al cortar, su sprite se corrige solo según la cámara nueva.

**Reglas:** no dos Camera Shot/Move del mismo personaje en el mismo Parallel. El Inspector avisa con warnings.

---

## 6. Asignar referencias

- **Markers de cámara:** creá un GO + `CameraShotMarker` (posición/rotación/FOV del plano).
  El desenfoque del nivel enfoca a la distancia de la cámara de gameplay. Si el plano está más cerca o más lejos, marcá **Disable Depth Of Field** en el marker.
- **Destinos de walk:** un Transform vacío en el mundo.
- **NPC scripted:** GO con `CharacterController` + `ScriptedNpcMotor` (+ Animator si querés Walk/Idle).
- **Explicit character:** en Move/Face/Play, Source = Explicit y arrastrá el Transform del NPC.

Usá **Ping** para ubicar lo que ya asignaste.

---

## 7. Probar en Play

1. Entrá a Play Mode.
2. Seleccioná el EventRunner.
3. Interactúá en el mundo **o** pulsá **Try Start** en el Inspector.
4. Mientras corre: **Cancel** corta el event (no marca Completed; el control vuelve).

---

## 8. Timeline (opcional)

Para cinemáticas largas y precisas:

1. GO con **Playable Director** + Timeline asset.
2. En el EventRunner: Add → **Timeline → Play Timeline** → asigná el Director.
3. El runner **espera** a que el Timeline termine (salvo que desactives Wait).
4. **Cancel** detiene el Timeline y limpia cámara/activaciones.

### DialogueCheckpoint (diálogo en medio del Timeline)

1. Abrí **Window → Sequencing → Timeline**.
2. Seleccioná el GO del Playable Director.
3. En el track de Markers: Add → **Dialogue Checkpoint Marker**.
4. Asigná un `DialogueAsset` y el modo:
   - **Pause And Wait** — pausa el Timeline, diálogo, al completar resume.
   - **Continue** — el Timeline sigue mientras corre el diálogo.
5. El mismo GO debe tener (o se añade solo) **Timeline Dialogue Bridge**.

Política de cámara: mientras corre Timeline, no pelees con CameraDirector (no bindees los slots del CameraDirector). Usá un VCam propio del Timeline si necesitás plano dirigido.

---

## 9. Diálogo sin Timeline

Add → **Dialogue → Start Dialogue** → asigná el asset.  
Por defecto espera a que el jugador termine el diálogo. Esc / cancel → el event no Completa.

Consequences del diálogo (en el asset) pueden SetFlag, OpenDoor, Move, **Play Audio**, etc. — **no** Camera Shot ni Parallel ni Start Dialogue anidado.

**Voz por línea:** en el Dialogue Editor, cada Dialogue Line tiene **Voice / Audio → Clip**. Arranca con el typewriter; se corta al Continue / cancel / siguiente línea. Necesita `AudioManager` en escena.

---

## 10. Puertas + Switch (Door Creator)

**Tools → ARPG → Level Design → Door Creator**

- **Auto / Key** — la puerta se maneja sola (proximidad o llave). No hace falta EventRunner.
- **Switch** — crea:
  1. `SimpleDoor` (Open Mode = Switch)
  2. `DoorSwitch` (Interact cerca)
  3. `EventRunner` en el mismo Switch, Start Mode = **Manual Only**, con action **Open Door**
  4. `InteractivePromptTrigger` (prompt del jugador)

Flujo: jugador cerca del switch → Interact → EventRunner → abre la puerta.

Para cutscene (cámara, wait, diálogo): seleccioná el **EventRunner del Switch** y agregá Actions **antes o después** de Open Door.

| Querés… | Dónde |
|---------|--------|
| Que solo se use una vez | EventRunner → **Execution Mode = Once** (+ Persist Once si debe guardarse) |
| Que la puerta quede abierta tras save | **SimpleDoor** → Persist State + Persistent Id |
| Prompt “Interact” | Ya viene `InteractivePromptTrigger` |
| Sonido / mesh palanca ON-OFF / no saltar cerca | **DoorSwitch** (Look & sound / Lock Jump) |

No uses Legacy Doors / One Shot / Persist del switch (están en Advanced solo por compat).

---

## 10b. Move Object (escalera, roca, puente…)

Para props que **se desplazan** (no puertas):

1. En el mesh (escalera, piedra…): Add Component → **Movable Object**.
2. Pose en escena = **Rest (A)**. Active (B) = **Offset** (ej. `Y = -4`) o un **Marker** vacío.
3. Persistencia: **Persist State** + **Flag Id** (`lab_ladder_down`). Al terminar el tween escribe el flag; al load hace snap.
4. En el EventRunner del switch (u otro):
   - Add → **World → Move Object** → asigná el `MovableObject`, State = **To Active**, Wait = ON.
   - Toggle OFF: otro Move Object → **To Rest**.

El `Ladder` de trepar no cambia: solo hace falta que el collider/trigger quede al alcance tras el move.

**Elevadores:** enciende **Carry Player** en el `MovableObject` y el jugador activo viaja con él mientras se anima (no con **Instant**). Úsalo en events con **Seizes Player Control**. Ejemplo: `Event-Interact-ElevatorRide` en ElevatorRoom; su destino es el marker `ElevatorArrival` del paso **Teleport**.

No hace falta un Set Flag aparte si Persist State está ON (el componente escribe el flag al llegar).

---

## 10c. Encounter Kill Gate (matar N enemigos → event)

**No** es “matar → abrir puerta”. Es: **matar N enemigos elegidos → arrancar un EventRunner**.  
Ese runner hace lo que quieras (Open Door, Move Object, Wait, Camera, FlagDrivenActive del boss, diálogo…).

### Setup

1. GO vacío (ej. `Encounter_RoomA`) + **Encounter Kill Gate** + **Event Runner**.
2. EventRunner → **Start Mode = Manual Only** (el gate lo dispara).
3. En el Kill Gate:
   - **Enemies**: arrastrá los malos que cuentan, **o** parenéalos bajo el GO y pulsá **Collect Children**.
   - **Required Kills**: `0` = todos los listados; `15` = bastan 15 aunque haya más en la lista.
   - **Persist Completion** + **Completed Flag Id** (`room_a_cleared`) para no re-disparar tras save.
4. En el EventRunner → Actions: Open Door / Move Object / Set Flag (boss vía FlagDrivenActive) / Wait / Camera…

### Spawns en runtime

En el prefab del enemigo: **Encounter Member** → asigná el Kill Gate. Al spawnear se registra solo.

### Ejemplos

| Querés… | Kill Gate | EventRunner Actions |
|---------|-----------|---------------------|
| Matar 3 → abrir puerta | 3 enemigos, Required = 0 o 3 | Open Door (+ Persist en la puerta) |
| Matar 15 de un área → boss | lista grande, Required = 15 | Set Flag + FlagDrivenActive del boss / Play Timeline / Dialogue |
| Matar un jefe concreto | 1 enemigo | cutscene, Move Object, flags… |

El gate **solo cuenta kills y llama `TryStart()`**. La consecuencia vive en el EventRunner.

Para mostrar/ocultar props tras un flag, usá **FlagDrivenActive** en el objeto (no hace falta un menú TestLab).

---

## 11. Checklist rápido

1. EventRunner + (opcional) WorldInteractable
2. Event Id si Persist Once
3. Actions en orden; Parallel solo donde hace falta
4. Delays en Parallel, no Wait hermanos para “stagger”
5. Si usaste Camera Shot y querés volver a gameplay, agregá **Camera Restore** y elegí cut (0) o blend (>0). Sin Restore, al terminar el event igual vuelve (cut).
6. Probar: completo + Cancel a mitad

### Cámara: cut vs blend (ida y vuelta)

```
1. Camera Shot     Transition = Cut   (o Blend + Blend Seconds)
2. Wait            1.5                (opcional: cuánto dura el plano)
3. Camera Restore  Blend Seconds = 0  → cut de vuelta
                   Blend Seconds = 1  → blend de vuelta
```

- **Ida** la elige el Camera Shot (Cut / Blend).
- **Vuelta** la elige el Camera Restore (0 = cut, >0 = blend).
- Cancel / fin sin Restore → vuelve en **cut** (no ease sorpresa).

---

## 12. Qué no hace esta herramienta

- No es un node graph ni un editor aparte.
- No convierte Actions ↔ clips de Timeline.
- No mueve miembros dormidos de la party.
- No anida Parallel dentro de Parallel.

## Diálogo con timer mientras el jugador camina

1. EventRunner con **Seizes Player Control** y **Stops Enemies** apagados.
2. **Start Dialogue**: `Lock World` = Keep Moving, `Progression Mode` = Automatic y `Auto Advance Hold Seconds` = pausa después de escribir cada línea.
3. Confirm completa la línea y luego pasa a la siguiente; Cancel quita el diálogo.
4. Cancel detiene el event sin marcarlo como completado. Para que no se repita: **Persist Once** y, como primera acción, **Mark Event Completed** con el mismo `eventId`.

## Mapa 3D del nivel

`Tools → ARPG → Level Design → Build Level Map From NavMesh` crea o actualiza en `Assets/Game/Art/Models/LevelMaps` un mapa de la escena abierta, sin props ni interactuables. Úsalo en `Model` de **Show Image**. Vuelve a ejecutarlo si cambia el nivel (con el NavMesh ya horneado).

### Marcas sobre el mapa

En **Show Image → Annotations**: `Pin` (con texto), `Area` (pinta el mapa alrededor de un punto; una por mapa) y `Route` (línea punteada con flecha por todos los puntos). El pin y la ruta se dibujan en 3D con la misma malla de holograma del mapa; `Color` los distingue de él. `Points` son objetos de la escena puestos en el lugar real del nivel.

- `Dialogue` + `Line Id`: aparece cuando ese diálogo muestra esa línea. Sin diálogo, aparece al abrir.
- `Already Drawn Flag`: si ese flag está activo al abrir, ya sale dibujada. Úsalo con el flag que marca la primera visita (`Set Flags On Finished` de **Start Dialogue**).
- `Start Angle` (de **Show Image**): lado del mapa que se ve al abrir. Elige uno donde la ruta no quede detrás del pin.

Ejemplo: `Event-Interact-LevelMap` en Hallway06.

## Piso sin escalones

`Tools → ARPG → Level Design → Smooth Floor Steps` crea o actualiza `ENVIRONMENT/Floor Smoothing Collider`: un collider invisible que convierte los desniveles pequeños (hasta 42 cm) entre piezas del piso en pendientes suaves. Vuelve a ejecutarlo si mueves piezas del piso (con el NavMesh ya horneado).
