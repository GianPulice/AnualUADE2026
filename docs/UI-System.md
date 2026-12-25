# Sistema de UI y Pausa — Guía para desarrolladores

Este documento explica cómo funciona la UI del juego: la arquitectura MVC, el ciclo de vida de las pantallas, la carga aditiva de escenas, el sistema de pausa, y las convenciones que hay que respetar al agregar features nuevas.

Está pensado para que alguien que se suma al proyecto pueda navegar el código y agregar pantallas nuevas sin romper lo existente.

> ⚠️ **Nota de idioma**: el código de `Assets/_Project/Scripts/` está íntegramente en inglés (comentarios,
> strings, logs y textos de UI). Este documento sigue en español. Ver `docs/CLAUDE.md` § Language rule.

---

## Pendiente

Lo que quedó de `TODO-UI.md`, borrado el 29/11/2026: lo demás estaba hecho, probado o descartado.

- **Ceguera de M3 sin cablear.** `BlindnessOverlayView` existe, pero no está en ningún prefab ni
  escena. Falta agregar a `HUDCanvas.prefab` un GameObject con un `CanvasGroup` negro y el
  `BlindnessOverlayView`. Escucha `ModuleEvents.OnPenaltyApplied` y dura `blindnessDuration`.
- **La victoria es el final del juego** (Iñaki, 29/11): la partida se gana cuando se resolvieron
  todas las bombas, al terminar todo el juego. Hoy cualquier `GameResultManager.ReportWin` dispara
  `OnRunWon`, y `SaveGame.HandleRunWon` marca el slot como RESOLVED. El `WinTrigger` del final del
  escape de Zona 1 también lo reporta, y después `Zone2EntryTeleport` sigue la partida. Todavía no
  marca nada porque en ese momento el slot no tiene archivo, pero el escape no tiene que contar
  como victoria.
- **Timers de los módulos: confirmar antes de cada build.** Hoy están en M1 900 s, M2 900 s y
  M3 180 s (`ScriptableObjects/Modules/M*_*.asset`, `timerDuration`). Cambiaron seguido (500, 30,
  600, 15 y, desde `62774265`, 900).
- **Sin decidir**, de la lista vieja:
  - el sonido al abrir un documento: `openSoundId` del `DocumentReaderController` está vacío en
    `LevelUI.unity`, y `sfx_puzzle_document_read_02` no tiene SO de sonido;
  - los labels de los botones del preset Lose de `CanvasResult.prefab`;
  - en la pantalla de slots: navegación con teclado o gamepad, desenfoque del vidrio de la ventana,
    barra del timer del módulo activo en la card y tooltip con el nombre del módulo en cada pip.

---

## 1. Visión general

El proyecto usa **carga aditiva de escenas** para componer la UI. En cualquier momento del juego hay varias escenas cargadas a la vez (`Data`, `SettingsScene` y las del grupo activo, p. ej. `WIRED_Zona1_Blockout` + `LevelUI`), cada una con responsabilidades distintas. La navegación entre menús no carga/descarga el juego entero — solo agrega o quita escenas específicas.

Cada pantalla sigue el patrón **MVC**:

- **Model** (`BaseScreenModel`) — estado puro (POCO, no MonoBehaviour). Persistencia, snapshots, lógica de datos.
- **View** (`BaseScreenView`) — solo presentación. Sliders, botones, textos. Expone `event Action` para que el controller se entere de los clicks.
- **Controller** (`BaseScreenController<TView, TModel>`) — orquesta. Suscribe handlers del view, llama métodos del model, decide cuándo abrir/cerrar.

La comunicación entre sistemas que viven en escenas distintas se hace por **eventos estáticos** (`GameResultManager.OnGameResult`, `NemesisEvents.OnChaseStarted`, `InventoryEvents.OnItemAdded`, etc.) o por **ScriptableObject event channels** (`ScreenEventChannel`). Nunca por referencias serializadas entre escenas (Unity las rompe).

---

## 2. La base: BaseScreenController / View / Model

### Archivos clave

| Archivo | Rol |
|---|---|
| `Assets/_Project/Scripts/UI/Screen/BaseScreenController.cs` | Clase genérica `<TView, TModel>`. Define `Open()`, `Close()`, hooks virtuales. |
| `Assets/_Project/Scripts/UI/Screen/BaseScreenView.cs` | Wrapper de `CanvasGroup` con `ShowAsync()`, `HideAsync()`, `Fade()`. |
| `Assets/_Project/Scripts/UI/Screen/BaseScreenModel.cs` | POCO con `Initialize()`, `IsInitialized`, evento `OnDataChanged`. |

### Lifecycle de una pantalla

```
Open()          →  OnBeforeOpen()  →  view.ShowAsync()  →  OnAfterOpen()
Close()         →  OnBeforeClose() →  view.HideAsync()  →  OnAfterClose()
```

Los 4 hooks (`OnBeforeOpen`, `OnAfterOpen`, `OnBeforeClose`, `OnAfterClose`) son virtuales en `BaseScreenController` y los override cada Controller concreto para hacer cosas específicas: Push/Pop en el `UIStateManager` (que es quien gobierna `Time.timeScale` y el cursor, ver §7.3), popular el view, etc.

### ShowAsync / HideAsync usan unscaledDeltaTime

**Importante**: los fades de `BaseScreenView.ShowAsync()` y `HideAsync()` usan `Time.unscaledDeltaTime`, así que **funcionan aunque `Time.timeScale = 0`**. Esto es clave porque varias pantallas (Pausa, Settings, SequencePanel, el reader en modo lectura) se abren con timeScale = 0 y deben poder animar el fade igual. El inventario ya no pausa (`PausesGame => false`).

El método genérico `Fade(alpha, duration)` **también** usa `Time.unscaledDeltaTime` (antes usaba `deltaTime` y el fade del prompt de interacción quedaba a medias en pausa). Un overlay que tiene que "congelarse" al pausar anima su alpha por su cuenta con `Time.deltaTime`, sin `Fade()`: era el caso de `VignetteChaseView` (borrada el 2026-10-05; la amenaza ahora es estática en el feed de cámara).

---

## 3. Carga aditiva: ScreenManager + ScreenEventChannel + SO_SceneList

### Archivos clave

| Archivo | Rol |
|---|---|
| `Assets/_Project/Scripts/Managers/ScreenManager.cs` | Singleton que carga/descarga grupos de escenas. Escucha eventos del channel. |
| `Assets/_Project/Scripts/ScriptableScripts/Screens/SO_SceneList.cs` | Base de datos: nombre de grupo (`"Menu"`, `"TestBlocking"`) → lista de escenas, y lista de escenas **persistentes**. El asset es `ScriptableObjects/Screen and Scenes/Scene List.asset`. |
| `Assets/_Project/Scripts/ScriptableScripts/Screens/ScreenEventChannel.cs` | Event channel ScriptableObject. Expone `RaisePushScreen(label)`, `RaisePopScreen()`, `RaiseClearAll()`. |
| `Assets/_Project/Scripts/BootingScene/BootingSceneLoader.cs` | Carga las escenas iniciales al arrancar el juego. |

### Cómo funciona la navegación

1. Algún código (ej: `MainMenuController.EnterGameplay`, desde New Game o un slot) hace `screenChannel.RaisePushScreen(firstSceneLabel)` — hoy `"TestBlocking"` (`WIRED_Zona1_Blockout` + `LevelUI`).
2. `ScreenManager.OnPushScreenRequestedWrapper(label)` recibe el evento.
3. Descarga el grupo activo anterior (si hay) y carga las escenas del nuevo grupo en paralelo (`UniTask.WhenAll`).
4. Mantiene un `Stack<string>` de pantallas activas para que `RaisePopScreen()` vuelva atrás.

**Escenas persistentes**: las que están en `SO_SceneList.persistentSceneNames` no se descargan nunca. Hoy son dos: `Data` y `SettingsScene`. `Bootstrap` las carga, empuja el primer grupo (`defaultStartGroup` = `Menu`) y se descarga a sí misma.

### Por qué importa la distinción persistente vs pushable

- **Pushable** (`Menu` = `MainMenu` + `MainMenuUI`, `TestBlocking` = `WIRED_Zona1_Blockout` + `LevelUI`, y los grupos de test `TestIñaki`, `TestNemesis`…, todos con `LevelUI`): se cargan/descargan según la navegación. Los managers que vivan ahí mueren al descargar. **`LevelUI` no es persistente**: viaja dentro de cada grupo de gameplay, así que sus controllers (`PauseManagerUI`, `InventoryManagerUI`, `DocumentReaderController`, `SequencePanelUIController`, `SkillCheckController`, el HUD) se recrean con cada nivel.
- **Persistente** (`Data`, `SettingsScene`): siempre vivas. Sus singletons (`PauseManager`, `UIStateManager`, `ModuleManager`, `ScreenManager` en `Data`; `SettingsController` en `SettingsScene`) se pueden invocar desde cualquier escena.

---

## 4. UI modales: el patrón de "controller persistente con static Instance"

Hay un grupo de UIs que se abren **sobre** la pantalla actual: Pausa, Settings, Inventario, SequencePanel (puzzles), SkillCheck, DocumentReader (notas). Estas no se cargan con el flujo de `ScreenManager` — viven en una escena de UI que ya está cargada y se invocan directo.

### Patrón común

Cada uno de estos controllers:

1. Vive en `LevelUI` (viaja con cada grupo de gameplay) o en `SettingsScene` (persistente; `SettingsController` está en el root de `CanvasSettings.prefab`).
2. Expone `public static SettingsController Instance { get; private set; }` (o el nombre que sea) y lo asigna en `Awake`.
3. Expone `public bool IsOpen` para que otros sistemas (típicamente `PauseManager`) sepan si está activo.
4. Tiene un método público `OpenScreen()` / `Open(data)` que cualquier código puede llamar.
5. **NO maneja su propia tecla de cierre.** Cada modal declara `CloseKey` (`ModalCloseKey`):
   **toda la UI de gameplay se cierra con TAB** (`UI/Close`: Tab, Select / B del joystick) y solo
   la pausa y Settings con ESC (`UI/Exit`). El `UIStateManager` escucha las dos actions y llama
   `RequestClose()` sobre la modal del top solo si la tecla es la suya; ESC sobre una modal de TAB
   abre la pausa encima. Los controllers no deben tener un `Update()` con `GetKeyDown`. (Desde el
   08/11; antes era `ConsumesEscape` y todo cerraba con ESC.)

Ejemplos en el código:
- `DocumentReaderController.Instance.Open(inventoryItem)` — invocado desde `PickupInteractable` al levantar una nota (modo lectura: congela el juego y detiene el timer del módulo con su propio `ModuleManager.PauseTicking`, porque ese timer corre sin escalar y `timeScale = 0` no lo frena).
- `DocumentReaderController.Instance.Open(documentData)` — invocado desde `NoteInteractable` (lectura in situ: el mundo sigue corriendo).
- `SequencePanelUIController.Instance.Open(panel)` — invocado desde `SequencePanelInteractable`.
- `SettingsController.Instance.OpenScreen()` — invocado desde `PauseManagerUI.HandleSettings()` y `MainMenuController.HandleSettings()`.
- `InventoryManagerUI.Instance.OpenInventory()` — invocado desde su propio `HandleInput()` con la action Player/Inventory (Tab). Solo abre: el cierre con TAB es del `UIStateManager`. No abre con otra modal arriba, ni capturado, tirado o escondido, ni en el frame en que un TAB cerró otra UI (`ClosedByKeyThisFrame`).

### Por qué `static Instance` y NO `Singleton<T>`

`Singleton<T>` (el de `Assets/_Project/Scripts/SingletonCreator/Singleton.cs`) está pensado para managers globales que pueden hacer `DontDestroyOnLoad`. Los controllers de UI persistente NO necesitan eso — la escena ya garantiza una sola instancia. Solo necesitan el accessor global. `public static T Instance { get; private set; }` + asignar en `Awake` es suficiente. (Excepción: `InventoryManagerUI` hereda de `Singleton<T>` con `CreateSingleton(false)`, sin `DontDestroyOnLoad`.)

---

## 5. Sistema de Pausa

### Componentes

| Archivo | Rol |
|---|---|
| `Assets/_Project/Scripts/Managers/PauseManager.cs` | Singleton<PauseManager> en `Data`. Guarda el estado de pausa, escucha Player/Pause, dispara evento estático `OnPauseStateChanged`. **No toca `Time.timeScale`**: lo pone el `UIStateManager` cuando `PauseManagerUI` hace Push. |
| `Assets/_Project/Scripts/UI/Screen/Pause/PauseModel.cs` | Estado `PauseState { Unpaused, Paused }`. |
| `Assets/_Project/Scripts/UI/Screen/Pause/PauseView.cs` | Botones Continue / Settings / Main Menu / Exit. |
| `Assets/_Project/Scripts/UI/Managers/PauseManagerUI.cs` | Controller (en `LevelUI`). Escucha `OnPauseStateChanged` y abre/cierra el view. |

### Flow de pausa

```
Usuario aprieta ESC
      │
      ▼
InputAction Player/Pause → PauseManager.TryToggleFromInput()
   (el KeyCode.Escape de Update() es solo fallback si no hay InputActionReference asignada)
      │
      ▼
¿Ya está en pausa? → sí: return (el cierre va por UI/Exit → PauseManagerUI.RequestClose)
      │
      ▼
¿Cambio de escena en curso, o no hay player cargado (menú)? → sí: return
      │
      ▼
¿Hay una UI bloqueante abierta? (ver §5.1)
      ├─ Sí  → return (ESC no hace nada; la UI se cierra con su propia tecla)
      └─ No  → Pause() → model.Pause() → state pasa a Paused → dispara OnPauseStateChanged
                    │
                    ▼
              PauseManagerUI.HandlePauseStateChanged(state)
                    │
                    ▼
              Open() → OnBeforeOpen() → UIStateManager.Push(this)
                                         (PausesGame: Time.timeScale = 0, cursor libre)
                    │
                    ▼
              view.ShowAsync() (fade con unscaledDeltaTime)
```

Al apretar Continue (o ESC), pasa lo inverso: `PauseManager.RequestUnpause()` → `model.Unpause()` → evento → `Close()` → `OnBeforeClose()` → `UIStateManager.Pop(this)`, que restaura timeScale y cursor cuando el stack queda vacío. Continue no cierra la modal que hubiera abajo (p. ej. el panel de secuencia): se vuelve a ella.

### 5.1 Guard de ESC — UIStateManager.IsBlockingPause

`PauseManager.TryToggleFromInput()` **no mantiene ninguna lista manual** de controllers. Delega completamente al `UIStateManager`:

```csharp
private void TryToggleFromInput()
{
    if (IsPaused) return;
    if (ScreenManager.IsInputLocked) return;
    if (!PlayerRegistry.HasPlayer) return;   // ESC en el menú no debe dejar la pausa trabada
    if (UIStateManager.Exists && UIStateManager.Instance.IsBlockingPause) return;
    Pause();
}
```

`UIStateManager.IsBlockingPause` retorna `true` si alguna modal en el stack declara `BlocksPause = true`. **Cuando agregás una UI modal nueva**, solo necesitás implementar `IModalUI` correctamente y hacer Push/Pop en UIStateManager — no hay lista que mantener manualmente.

### 5.2 Bloqueo de inputs del player

`PauseManager` expone:

```csharp
public static bool IsGameplayInputBlocked
    => (Exists && Instance.IsPaused)
    || (UIStateManager.Exists && UIStateManager.Instance.IsAnyModalOpen)
    || ScreenManager.IsInputLocked;   // también durante un cambio de escena
```

`IsAnyModalOpen` es `true` cuando hay al menos una modal en el stack del `UIStateManager`, **sin importar si tiene `PausesGame = true` o false**. Eso significa que el player queda bloqueado aunque el tiempo no esté pausado (ej: leyendo un documento). Los scripts que lean `Input.*` directamente (movimiento, agarre de objetos, etc.) hacen early return:

```csharp
private void Update()
{
    if (PauseManager.IsGameplayInputBlocked) return;
    // ...lectura de input
}
```

`Time.timeScale = 0` ya congela el movimiento físico, pero NO previene que `Input.GetButtonDown("Crouch")` se dispare. El guard es necesario para inputs que cambian estado lógico.

---

## 6. Settings: caso de estudio

Settings es la UI más sofisticada hoy y muestra todos los patrones juntos.

### Estructura

```
SettingsScene (escena persistente)
└─ CanvasSettings (instancia de CanvasSettings.prefab; SettingsController en el root)
    └─ SettingsRoot (SettingsView + CanvasGroup)
        ├─ TopBar (BackButton)
        └─ Body
            ├─ TabsColumn (SettingsTabSelector: Tab_Brightness, Tab_Controls, Tab_Screen, Tab_Volume)
            └─ ContentColumn
                ├─ PanelsHost
                │   ├─ Panel_Brightness (SettingsPanelBrightnessView — brillo, contraste, gamma, CRT, dither)
                │   ├─ Panel_Controls   (SettingsPanelControlsView — leyenda de teclas en filas de 64 px, sensibilidad, y en una línea cada una: invertir Y, sprint toggle/hold y agacharse toggle/hold. Claves Settings_SprintToggle / Settings_CrouchToggle, las lee GameInput. Spacing 6: con más filas el panel se pasa del borde inferior)
                │   ├─ Panel_Screen     (SettingsPanelScreenView — resolución, modo, FPS, Graphics Low/Medium/High (GraphicsQualityApplier), VSync)
                │   └─ Panel_Volume     (SettingsPanelVolumeView — master, música, SFX)
                └─ Footer (BtnApply / BtnReset)
```

### Modelo con snapshot/revert

`SettingsModel` tiene los valores actuales (`MasterVolume`, `Sensitivity`, etc.) y un snapshot interno (`_snapMaster`, `_snapSensitivity`, etc.). Al abrir, `TakeSnapshot()` captura el estado. Si el usuario cambia sliders y aprieta **Back**, `Revert()` restaura el snapshot. Si aprieta **Apply**, persiste en PlayerPrefs, llama `AudioManager.SetMasterVolume(...)`, dispara `OnSettingsApplied` (evento estático) y vuelve a tomar snapshot.

### Por qué un evento estático

`CameraSensitivityApplier` vive en el prefab del player (`Player.prefab`, escena de gameplay; también en `HidingSpot.prefab`). `SettingsModel` vive en `SettingsScene`. **Son escenas distintas — no hay forma de pasarle referencia directa**. El evento estático `SettingsModel.OnSettingsApplied` permite que `CameraSensitivityApplier.HandleSettingsApplied()` se entere sin coupling.

Este patrón se repite en todo el proyecto:
- `NemesisEvents.OnChaseStarted` → escuchado por `PlayerCameraFeed` (sólo si `threatOnlyWhileChasing`), `NemesisChaseMusic` y `NemesisTension`.
- `InventoryEvents.OnItemAdded` → escuchado por `InteractionPromptView`, `InteractionNotificationFeed`.
- `GameResultManager.OnGameResult` → escuchado por `WinController`, `ResultScreenController`.

### Sub-views por tab

`SettingsView` no implementa los sliders directamente — delega en sub-views (`SettingsPanelVolumeView`, etc.) que viven en GameObjects hijos. Cada sub-view:

1. Tiene sus `[SerializeField] Slider` / `Toggle`.
2. Suscribe sus listeners en `Awake`, los limpia en `OnDestroy`.
3. Re-emite los cambios con su propio `event Action<float>` (ej: `OnMasterChanged`).
4. Expone `Populate(model)` para refrescar valores cuando Settings se abre.

`SettingsView` agrega esos eventos en `WireXxxPanel()` y los re-emite en sus propios eventos públicos para que `SettingsController` solo conozca a `SettingsView`.

### Quién aplica cada opción

Ya no queda ningún panel "placeholder": los cuatro escriben en el model, y los campos los leen
appliers suscritos a `SettingsModel.OnSettingsApplied` que leen las keys de PlayerPrefs:
`PostProcessSettingsApplier` (brillo/contraste/gamma), `PS1EffectApplier` y `UIPSXSettingsApplier`
(CRT/dither, mundo y UI), `ScreenSettingsApplier` (resolución/modo/FPS/VSync),
`CameraSensitivityApplier` (sensibilidad + invertir Y), `AudioBackgroundApplier` y
`AmbienceComfortApplier`. Ver la tabla key → applier en `docs/CLAUDE.md`.

El modo "Fullscreen" de Options aplica `FullScreenWindow`, igual que "Borderless": nada usa
`ExclusiveFullScreen`, que en DX12 crashea al perder el foco (UUM-134743; ver `ScreenSettingsApplier.Modes`).

Sin control en Options todavía:

- Rebinding de teclas (`SettingsPanelControlsView` muestra labels estáticos).
- `Settings_VHSGlitch`: la lee `UISignalStaticBurst` (1 = prendido, default si falta), pero ni
  `SettingsModel` ni Options la tienen. `GlitchController` se borró: no estaba en ninguna escena.
- `Settings_AudioInBackground` y `Settings_LowFreqAmbience`: están en `SettingsModel` (con
  snapshot/revert) y tienen applier, pero ningún panel llama `SetAudioInBackground` /
  `SetLowFreqAmbience`, así que en la práctica quedan en su default.

## 7. Convenciones que hay que respetar

### 7.1 Suscripción a eventos estáticos: Awake / OnDestroy

```csharp
private void Awake()
{
    GameResultManager.OnGameResult += HandleGameResult;
}

private void OnDestroy()
{
    GameResultManager.OnGameResult -= HandleGameResult;
}
```

**NO usar OnEnable/OnDisable para eventos estáticos**. El delegado vive más allá del lifecycle del GameObject. Si te suscribís en OnEnable y se desactiva temporalmente el objeto, perdés los disparos en ese intervalo — casi siempre eso es bug, no feature.

**OnEnable/OnDisable es para**:
- `InputAction.Enable()` (patrón estándar de Unity InputSystem).
- ScriptableObject event channels en managers que se activan/desactivan a propósito.
- Suscripciones a componentes hijos que comparten lifecycle con el padre y que querés bloquear cuando el padre está disabled.

**Hooks estáticos a `GameSession.OnNewSessionStarting`**: registrarlos con
`[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]`, **no** con
`SubsystemRegistration`. `GameSession` limpia ese evento en `SubsystemRegistration`, y Unity no ordena
métodos del mismo tipo de carga: si el hook corría primero quedaba borrado. Así pasó con
`GameResultManager.ResetSession` (WIR-035: después del primer resultado se ignoraba el `WinTrigger`) y
con `InputHintEvents` (los hints no volvían a salir en la segunda partida).

### 7.2 Show/Hide de pantallas: nunca SetActive directo en código de UI

Usar siempre `view.ShowAsync()` / `view.HideAsync()` (o `BaseScreenController.Open()` / `Close()`). Eso garantiza:
- Fade visual consistente.
- `interactable`/`blocksRaycasts` se setean correctamente (bloqueo de clicks durante fade).
- `gameObject.SetActive(false)` al final del HideAsync libera el objeto del frame loop.

**Excepción**: vistas que necesitan estar permanentemente activas y suscriptas (ej: `InteractionPromptView`). Esas usan solo `CanvasGroup.alpha` para mostrar/ocultar, **nunca SetActive**, porque desactivar el GameObject dispararía OnDisable y desuscribiría eventos.

### 7.3 Cuando agregar una UI modal nueva

Checklist:

1. ¿Vive en escena persistente o pushable? Si necesita ser invocada desde varios contextos, persistente.
2. Si es persistente: `public static T Instance` + asignar en `Awake`.
3. `public bool IsOpen` para consultas externas (guards en otros sistemas).
4. **Implementar `IModalUI`** con las cuatro propiedades y `RequestClose()`:
   - `ModalId` — string único, para logs y deduplicación.
   - `CloseKey` — `Tab` para cualquier UI de gameplay, `Escape` solo para la pausa y lo que cuelga de ella (Settings), `None` si ninguna tecla la cierra (pantallas de resultado, cinemáticas). El `UIStateManager` llama `RequestClose()` cuando se aprieta esa tecla con la modal arriba.
   - `BlocksPause` — si `true`, la pausa no puede abrirse encima.
   - `PausesGame` — si `true`, el `UIStateManager` pone `Time.timeScale = 0`. Si `false`, el tiempo sigue corriendo pero el input del player igual queda bloqueado (porque `IsAnyModalOpen = true`).
5. En `OnBeforeOpen`: `UIStateManager.Instance.Push(this)`. En `OnBeforeClose`: `UIStateManager.Instance.Pop(this)`. **No tocar `Time.timeScale` ni `Cursor` directamente** — el UIStateManager los gobierna.
6. Si tu pantalla se abre **encima** de otra que ya pausó: no cambies nada de timeScale, el stack del UIStateManager lo resuelve solo.

### 7.4 Time.timeScale = 0: qué se rompe

- `Time.deltaTime` queda en 0 → cualquier `Update` que use eso para animar se congela.
- `WaitForSeconds` se queda esperando para siempre (usar `WaitForSecondsRealtime`).
- `Coroutines` con `yield return null` siguen disparando — pero `Time.deltaTime` es 0 dentro.

**Lo que NO se rompe**:
- `Input.GetKey*` sigue funcionando (por eso necesitamos el guard `IsGameplayInputBlocked` para bloquear input lógico).
- `Time.unscaledDeltaTime` sigue avanzando (lo usan los fades y tweens de UI y el tiempo de sesión de `ModuleManager`).
- UniTask con `UniTask.Yield(PlayerLoopTiming.Update)` corre con o sin timeScale.

### 7.5 Escalado y anclaje: márgenes fijos, no fracciones

El proyecto tiene **14 Canvas Scaler** (13 prefabs en `Prefabs/UI` + el `CrosshairCanvas` de `LevelUI.unity`), y el
layout ya está calibrado a 1920x1080. Las reglas de abajo existen para que agregar un nodo no
descalibre el resto.

**El criterio de aceptación es doble**, y hay que cumplir los dos:

1. A **1920x1080** el resultado tiene que ser **idéntico** al original. Si algo se movió aunque sea
   un pixel a la resolución de referencia, el anclaje está mal.
2. En el resto de las resoluciones, **nada puede quedar fuera del canvas**. Probar contra las cinco
   de referencia — 1920x1080, 2560x1440, 3840x2160, 1366x768 y 1280x720 (la lista del juego ahora
   sale del monitor, `ScreenSettingsApplier.AvailableResolutions`, pero estas cinco siguen siendo las de prueba).
   Son todas 16:9, así que un fallo acá casi siempre es un anclaje en fracciones, no un problema de
   aspect ratio.

**Reglas concretas:**

- **Las tiras horizontales van con márgenes fijos.** Una topbar, un footer o una barra de hints se
  anclan con **stretch + inset** (left/right en pixeles, alto fijo), **nunca** con `anchorMin`/
  `anchorMax` en fracciones. Una fracción escala el alto de la tira con la pantalla, y una topbar de
  28px se convierte en una de 56px a 4K.
- **Los textos de una línea van a tamaño fijo, anclados a un punto** — esquina o borde —, **no
  estirados**. Un `TextMeshProUGUI` estirado reflowea distinto en cada resolución, y con
  `DotLeader()` (relleno de puntos por conteo de caracteres) eso rompe la alineación de la lista
  entera.
- **El relleno de puntos depende de fuente monoespaciada.** `InventoryTextFormat.DotLeader()` calcula
  sobre un ancho fijo **en caracteres**, no en pixeles. Funciona porque todo el inventario está en
  Share Tech Mono. Cambiar cualquier fila a una fuente proporcional desalinea la columna.

### 7.6 Animaciones de UI con LeanTween

Dos reglas, y las dos vienen de bugs reales:

- **`LeanTween.cancel(gameObject)` antes de cada tween nuevo.** Sin eso, dos tweens sobre la misma
  propiedad corren a la vez y el último en escribir gana por frame — el objeto tiembla o queda a
  mitad de camino. Es especialmente fácil de provocar donde hay **pooling**: un `ItemSlotView`
  reciclado puede traerse el tween del item anterior.
- **`setIgnoreTimeScale(true)` siempre.** La pausa, Settings, el panel de secuencia y el reader en
  modo lectura abren con `Time.timeScale = 0` (lo pone el `UIStateManager` cuando alguna modal declara
  `PausesGame = true`; el inventario ya no). Un tween que no ignora el timeScale se congela a mitad de
  la animación y no termina nunca.

**Con pooling, el tween se dispara en el `Setup()` de la fila, no en `Awake`.** El `Awake` de un
objeto pooleado corre una sola vez, la primera; las apariciones siguientes reusan el mismo
GameObject y nunca lo vuelven a llamar.

La misma lógica aplica a cualquier animación por código, no solo a LeanTween: los fades de
`BaseScreenView.ShowAsync()`/`HideAsync()` usan `Time.unscaledDeltaTime` por esta razón, y
`UISlideTransition` expone `ignoreTimeScale` (default `true`) por lo mismo. Ver §7.4.

### 7.7 Sorting order de los canvas

Los canvas de UI son todos **Screen Space - Overlay**, así que quién tapa a quién lo decide únicamente
el `sortingOrder` del Canvas raíz — la jerarquía no interviene, porque viven en escenas distintas.
La escalera vive en los prefabs; ninguna escena la pisa:

| Orden | Canvas |
|---|---|
| 0 | CanvasMainMenu, CanvasSaveSlots |
| 1 | Inventory Canvas, HUDCanvas |
| 3 | CanvasResult, CanvasWin |
| 5 | `HUDCanvas` › `Taskbar` (Canvas anidado con `overrideSorting`: la barra del Arquitecto queda encima del inventario). Queda también encima de Result/Win, pero esos abren un modal y la barra se esconde con su `ModalVisibilityGate` (sólo ignora `Inventory` y `StabilizationCheck`) |
| 50 | SequencePanelCanvas, SkillCheckCanvas |
| 60 | DocumentReaderCanvas |
| **70** | **CanvasPause** |
| **80** | **CanvasSettings** |
| 100 | InteractionCanvas (se esconde solo ante cualquier modal, ver `InteractionPromptView.HandleModalPushed`) |
| 1000 | CrosshairCanvas (objeto de escena en `LevelUI`, no es prefab). Queda por encima del fade de captura del HUD: por eso lleva un `CaptureCanvasGate`, que apaga el Canvas mientras dura la captura |
| 32000 | UI_LoadingScreen |

> **Sin overrides de `m_SortingOrder` en las escenas.** Hasta el 22/09 `LevelUI.unity` y
> `SettingsScene.unity` pisaban el orden (overrides de `326a6790`, anteriores a que la pausa y Settings
> subieran a 70/80 en `ae59f620`). En juego, la pausa quedaba en 50, debajo del reader, y el prompt en 1.
> Se revirtieron. El HUD bajó de 3 a 1 **en el prefab**, que es lo que valía en juego, para seguir
> debajo de Result/Win. Si un canvas tiene que cambiar de lugar, cambialo en el prefab y fijate que la
> instancia no quede con override (en el Inspector el campo aparece en negrita).

Dos reglas que la escalera codifica y que conviene no romper:

- **La pausa va encima de todo modal de gameplay.** `PauseManager.TryToggleFromInput()` la describe como
  un overlay global: se abre sobre el inventario, el reader y el panel de secuencia, y sólo respeta
  `IModalUI.BlocksPause`. Si un modal nuevo necesita quedar por encima, la respuesta es que declare
  `BlocksPause => true`, no que suba su canvas por encima de 70.
- **Settings va encima de la pausa**, porque se abre desde ella. (Con los overrides de hoy se sigue
  cumpliendo: 51 contra 50.)

`CanvasCRTPresenter` copia el `sortingOrder` del canvas al canvas overlay donde dibuja el tubo, así
que la escalera vale igual para las pantallas que pasan por CRT.

### 7.8 La barra de tareas del Arquitecto (`HUDCanvas` › `Taskbar`)

El HUD se lee como la pantalla del Arquitecto, que mira al jugador. Abajo hay una barra Win95 de 52 u
(stretch, alto fijo) con sus apps:

- **FEED_03**: la cámara. Está hundida mientras no haya otra app al frente.
- **LEDGER.EXE**: el inventario. Se hunde con `OnInventoryToggled(true)`; con `OnItemAdded` titila y
  queda con un `+` grande (sin contador) hasta la próxima apertura. La ventana sale del botón
  (`LedgerWindowOrigin`) y vuelve ahí al cerrar.
- **DEVICE.EXE**: el timer del módulo (`M1 14:35`, `--:--`, `DISARMED` / `FAILED`). Lo que se pone
  ámbar y rojo es el TEXTO del tiempo, con las etapas y el parpadeo del readout del feed; el botón no
  cambia de color.
- Los botones levantados son gris oscuro (`SurfaceButton`, #3A3A3A) con texto blanco; el hundido,
  `SurfacePanel`. Con el inventario abierto no muestra el valor, porque
  lo muestra la banda del inventario.
- **CONSOLE**: los comentarios escritos del Arquitecto. Titila mientras tipea y queda hundido con la
  ventanita abierta (`ConsoleTaskButton`).

A la derecha está el tray con `[TAB] LEDGER` y el reloj diegético (`TaskbarClock`, arranca a las 02:00).

- **Siempre visible durante el nivel**, también en cinemáticas, cámaras de seguridad y captura. Se
  esconde sólo bajo modales que no sean `Inventory` / `StabilizationCheck`.
- **No es clickeable**: el Canvas anidado no tiene `GraphicRaycaster` y todo va con
  `raycastTarget = false`.
- **El timer vive en DEVICE.EXE.** La intro del módulo sigue en el feed (banner y cuenta en el medio),
  viaja hacia el botón (`TaskbarDock`) y al aterrizar el feed dispara `PlayerCameraFeed.OnReadoutDocked`
  y deja vacía su línea. Si el inventario está abierto, la intro espera a que se cierre.
- Scripts en `Scripts/UI/HUD/Taskbar/`: `TaskbarButtonView` (presentación), `FeedTaskButton`,
  `LedgerTaskButton`, `DeviceTaskButton`, `TaskbarClock`, `TaskbarDock`. Los textos y el titileo son
  lógica pura con tests (`Scripts/Utils/TaskbarText.cs`, `TaskbarFlash.cs`).
- El borde inferior del `Inventory Canvas` › `LAYOUT` sube 52 u para que la barra no lo tape.

**La consola del Arquitecto** (`Taskbar` › `Console`). Son notas que él escribe por su cuenta, para
divertirse; el jugador no la controla.
- `ConsoleCommentDirector` escucha el juego y elige el texto en `SO_ConsoleCommentBank`
  (`ScriptableObjects/Architect/`). Lo que escucha: objeto agarrado, puzzle resuelto, módulo arrancado /
  desarmado / explotado, persecución, esconderse, captura, cambio de área, quieto, 10 min dando vueltas
  sin resolver nada (`Wandering`), 3 min de módulo (`TimerLow`) y, cada tanto, nada (`Ambient`).
- `KeyPicked`: agarró una llave (categoría `Key`); si el banco no tiene comentario para llaves usa el de
  `ItemPicked`. `HighFall`: cayó al menos `fallCommentMeters` (1.5 m, en el banco) en una caída real
  (`PlayerEvents.OnLanded`, con los metros; el knockdown sigue siendo desde 2 m). Las dos entradas son
  `Important`: si llegan dentro del hueco entre comentarios esperan en vez de descartarse.
- Lo publica con `ConsoleEvents.OnCommentPosted`, con la hora de `TaskbarClock.Now`.
- Ritmo (`ConsoleQueue`): un intervalo al azar de 25 a 35 s entre comentarios; los opcionales que caen
  adentro se descartan y los importantes esperan. Puede escribir mientras habla la voz. Bajo un modal
  que no sea el inventario o el chequeo de estabilización espera, y tampoco escribe desde la captura
  hasta que vuelve la imagen. Por iniciativa propia (`Ambient`) escribe cada 90 a 180 s sin otro
  comentario (`ambientSeconds`, aparte del intervalo mínimo). `Wandering` cuenta tiempo de juego desde
  el último puzzle resuelto, camine o no; `Wandering`, `Idle` y `TimerLow` se marcan como dichos solo si
  el comentario entró a la cola.
- `ConsolePopupView`: la ventanita sale del botón, tipea el comentario, lo deja 2.5 s y se cierra.
  Muestra **3 líneas como máximo**: el comentario nuevo primero y el anterior, apagado, en lo que sobra.
  Una captura la cierra al instante. No toma raycasts.
- Mientras está abierta, `SubtitleLiftForConsole` (en `ArchitectSubtitle`) sube los subtítulos por encima.
- `ConsoleLog` guarda todo lo escrito en la run (para el pie del LEDGER).
- **Cómo agregar comentarios:** en `SO_ConsoleCommentBank`, elegir el disparador y escribir el texto
  plano, sin hora, sin `>` y sin saltos. Opcional: `matchId` para un objeto, puzzle o área puntual (gana
  sobre el general). Si un texto no entra en 3 líneas, el Inspector avisa en la consola de Unity.
  `repeatChance` (15 %) es la chance de que salga de nuevo el último que se mostró (uno que la cola
  descartó no cuenta como usado).

---

## 8. Cómo agregar una pantalla nueva (mini-tutorial)

Supongamos que querés agregar una pantalla de **estadísticas de la partida**, accesible desde Pausa.

### Paso 1: Decidir lifecycle

- ¿La abre algún botón desde otra UI? → persistente, con `static Instance`.
- ¿Es parte de un flujo lineal (Menu → Stats → Level)? → pushable, vía `ScreenEventChannel`.

Asumamos persistente para este ejemplo.

### Paso 2: MVC

Crear:
- `StatsModel : BaseScreenModel` — campos de stats (tiempo, items recolectados, muertes, etc.).
- `StatsView : BaseScreenView` — labels TMP, botón cerrar.
- `StatsController : BaseScreenController<StatsView, StatsModel>` — con `static Instance`, `IsOpen`, `OpenScreen()`.

### Paso 3: Suscribir desde donde se llama

En `PauseManagerUI.cs`, agregar un botón nuevo en `PauseView` y handler:

```csharp
private void HandleStats() => StatsController.Instance?.OpenScreen();
```

### Paso 4: Implementar IModalUI en StatsController

```csharp
public string ModalId        => "Stats";
public ModalCloseKey CloseKey => ModalCloseKey.Tab;   // TAB cierra Stats, como toda la UI de gameplay
public bool   BlocksPause    => true;   // pausa no se abre encima
public bool   PausesGame     => true;   // congela tiempo al abrir
public void   RequestClose() => CloseSafe().Forget();
```

En `OnBeforeOpen`: `UIStateManager.Instance.Push(this)`. En `OnBeforeClose`: `UIStateManager.Instance.Pop(this)`.
No hace falta ningún `Update()` con `GetKeyDown` — el `UIStateManager` maneja TAB vía `UI/Close` (y ESC vía `UI/Exit`) y llama `RequestClose()` automáticamente.

### Paso 5: Setup en Unity

- Crear escena `UI_Stats`, agregarla al `SO_SceneList` como **persistente**.
- En esa escena, GameObject raíz con `StatsController` + Canvas hijo con `StatsView`.
- Asignar la view en el Inspector del controller.

Listo. La pantalla se abre desde Pausa, TAB la cierra (gestionado por UIStateManager), y el timeScale y cursor quedan en manos del stack modal.

---

## 9. Mapa rápido de archivos

```
Assets/_Project/Scripts/
├─ BootingScene/
│   └─ BootingSceneLoader.cs              ← carga escenas iniciales
├─ Managers/
│   ├─ ScreenManager.cs                   ← carga aditiva de grupos
│   ├─ PauseManager.cs                    ← singleton de pausa, delega ESC guard a UIStateManager
│   ├─ AudioManager.cs                    ← SetMasterVolume/Music/SFX
│   ├─ GameResultManager.cs               ← evento OnGameResult (Win/Lose)
│   ├─ InteractionManager.cs              ← cast por la mira (InteractionProbe) + GameInput.InteractPressed
│   ├─ InventoryManager.cs                ← lista de ítems (lógica de negocio, no UI)
│   └─ PuzzleStateManager.cs              ← flags de puzzles/sockets/puertas/válvulas (sin persistencia)
├─ ScriptableScripts/
│   └─ Screens/
│       ├─ SO_SceneList.cs                ← base de datos de grupos + persistentes
│       └─ ScreenEventChannel.cs          ← canal Push/Pop/ClearAll
├─ UI/
│   ├─ Screen/
│   │   ├─ BaseScreenView.cs              ← ShowAsync/HideAsync (unscaledDeltaTime)
│   │   ├─ BaseScreenController.cs        ← Open/Close + hooks
│   │   ├─ BaseScreenModel.cs             ← POCO con Initialize/NotifyDataChanged
│   │   ├─ Pause/
│   │   │   ├─ PauseModel.cs              ← state machine de pausa
│   │   │   └─ PauseView.cs               ← botones continue/settings/main menu/exit
│   │   ├─ Settings/
│   │   │   ├─ SettingsModel.cs           ← campos + PlayerPrefs + snapshot/revert
│   │   │   ├─ SettingsView.cs            ← raíz que delega en sub-views
│   │   │   ├─ SettingsController.cs      ← static Instance + OpenScreen()
│   │   │   ├─ SettingsTabSelector.cs     ← cambio de tab
│   │   │   ├─ SettingsPanelVolumeView.cs
│   │   │   ├─ SettingsPanelControlsView.cs
│   │   │   ├─ SettingsPanelBrightnessView.cs
│   │   │   └─ SettingsPanelScreenView.cs
│   │   ├─ Document/                      ← DocumentReader (notas)
│   │   ├─ Win/                           ← WinController/View
│   │   ├─ Result/                        ← ResultScreenController/View + ResultPresentation
│   │   │                                    (reemplazó a LoseController y GameOverController)
│   │   ├─ Loading/                       ← LoadingController/View
│   │   └─ MainMenu/                      ← MainMenu, SaveSlots
│   ├─ Managers/
│   │   ├─ UIStateManager.cs              ← stack de modales: timeScale, cursor, ESC (UI/Exit)
│   │   ├─ PauseManagerUI.cs              ← controller del view de pausa
│   │   ├─ InventoryManagerUI.cs          ← Tab abre; el cierre con Tab es del UIStateManager (los módulos están en ModuleManager)
│   │   ├─ SequencePanelUIController.cs   ← puzzles de secuencia
│   │   └─ SkillCheckController.cs        ← skill check
│   ├─ Interaction/
│   │   ├─ InteractionPromptView.cs       ← prompt "Pick up X", "You need X"
│   │   └─ SequencePanel*/SkillCheck*     ← model + view de cada puzzle
│   └─ HUD/
│       ├─ ModuleTimerBeeper.cs           ← bip de los últimos segundos del módulo
│       ├─ InteractionNotificationFeed.cs ← feed de notificaciones
│       ├─ HidingOverlayView.cs           ← lo que se ve desde el escondite
│       ├─ HidingOverlayLayer.cs          ← una capa del overlay: a qué tipo de escondite responde
│       ├─ BreathHoldMeterView.cs         ← medidor de aliento
│       ├─ ModalVisibilityGate.cs         ← oculta un nodo del HUD bajo modales
│       ├─ CaptureCanvasGate.cs           ← apaga un Canvas durante la captura (el punto central)
│       └─ Vignette/                      ← Vignette de proximidad (la roja de chase se borró el 2026-10-05)
├─ Player/
│   ├─ PlayerCameraController.cs          ← Cinemachine config + lock del cursor
│   ├─ CameraSensitivityApplier.cs        ← aplica Settings_Sensitivity + InvertY al rig
│   ├─ CameraInputBlocker.cs              ← apaga el InputAxisController con modal abierta
│   └─ Player FSM/                        ← state machine del player
│       └─ PlayerStateManager.cs          ← movimiento, lee inputs (no existe PlayerController.cs)
└─ Interactables/
    └─ ...                                ← items, doors, sockets (implementan IInteractable)
```

---

## 10. Bugs conocidos y caveats

### 10.1 PauseManager.OnEnable/OnDisable con InputAction
`pauseAction.action.performed += _ => Toggle();` crea un lambda nuevo cada vez. El `-=` correspondiente crea otro lambda distinto, así que el unsubscribe no funciona. Resuelto: `PauseManager` cachea el handler en `pauseActionHandler` y lo reutiliza en `OnEnable`/`OnDisable`. Verificar si hay otros lugares en el proyecto con el mismo patrón.

### 10.2 Doble ESC durante fade de Settings
Si apretás ESC dos veces muy rápido (en los 300ms del fade out), el segundo ESC puede llegar al PauseManager porque `SettingsController.IsOpen` ya pasó a false al inicio del fade. Resultado: despausa el juego. Edge case chico, ignorable salvo que importe.

### 10.3 ~~GameResultManager — estado estático persistente~~ ✅ Resuelto
`GameResultManager.ResetSession()` corre en cada `GameSession.BeginNewSession()`, colgado de `GameSession.OnNewSessionStarting` (ver §7.1 por qué con `AfterAssembliesLoaded`). `MainMenuController.EnterGameplay()` llama `BeginNewSession()` antes de empujar el grupo de gameplay, y lo usan tanto New Game como la elección de un slot (`HandleSlotSelected`), así que el Load Game futuro ya pasa por ahí.

### 10.4 ~~DocumentReader — race condition ESC con PauseManager~~ ✅ Resuelto en modo lectura
`DocumentReaderController` declara ahora `BlocksPause => isOpen && pausesWhileOpen`: en **modo lectura** (la hoja que se abre sola al agarrar una nota) la pausa queda bloqueada, así que ESC no hace nada y la hoja se cierra con TAB. Además el juego ya está congelado, así que la pausa no aportaría nada. (Igual, la pausa ordena en 70, por encima del reader; ver §7.7.)

**Sigue abierto en lectura in situ** (`Open(SO_DocumentData)`, desde `NoteInteractable`): ahí el mundo sigue corriendo y la pausa tiene que poder abrirse, así que `BlocksPause` queda en `false` y la race condition original aplica igual. Hoy no hay ninguna `NoteInteractable` colocada en ninguna escena, así que no se manifiesta.

---

## 11. Eventos estáticos del proyecto (referencia rápida)

| Evento | Dispara | Escuchan |
|---|---|---|
| `PauseManager.OnPauseStateChanged` | toggle de pausa | PauseManagerUI, AudioBackgroundApplier, ModuleManager |
| `GameResultManager.OnGameResult` | ReportWin/ReportLoss/ReportGameOver (Win y GameOver pueden pasar antes por un presenter, ver abajo) | WinController, ResultScreenController, CaptureFadeView, SkillCheckController (+ audio del Nemesis y EscapeSequenceDirector) |
| `SettingsModel.OnSettingsApplied` | Apply en Settings | los appliers de §6, UISignalStaticBurst |
| `NemesisEvents.OnChaseStarted/Ended` | Nemesis entra/sale de `{Chasing, Catch}` | PlayerCameraFeed, NemesisChaseMusic, NemesisTension |
| `NemesisEvents.OnProximityChanged` | cada frame, distancia real al player | VignetteProximityView, PlayerCameraFeed (bloques corruptos y overlay corrupto que crecen con la cercanía, sólo en persecución) |
| `NemesisEvents.OnStateChanged` | el Nemesis cambia de estado | NemesisAudio, NemesisChaseMusic |
| `NemesisEvents.OnCaptureResolved` | terminó la captura: el Nemesis ya se reubicó | CaptureFadeView (+ PlayerStateManager, EscapeChaseRestart) |
| `InteractionEvents.OnTargetChanged` | InteractionManager cambia interactable activo | InteractionPromptView, DocumentReaderController (auto-close in situ), ItemGlint, ItemProximityHighlight |
| `InteractionEvents.OnGlobalMessage` | cualquier sistema publica un mensaje de interacción | InteractionNotificationFeed |
| `InventoryEvents.OnItemAdded/Removed` | item entra/sale del inventario | InteractionPromptView, InventoryManagerUI, InteractionNotificationFeed (sólo Added) |
| `ModuleEvents.OnTimerTick/OnStateChanged/OnExploded` | `ModuleManager` (los viejos `InventoryEvents.OnModule*` ya no existen) | ModuleHUDView, ActiveModuleDisplay, ModuleTimerBeeper (el feed de la cámara lee el ModuleManager directo) |
| `ModuleEvents.OnTimeAdjusted` | `ModuleManager.ApplyTimePenalty` / `ApplyTimeBonus`, con el delta aplicado | ActiveModuleDisplay |
| `UIStateManager.OnModalPushed/Popped` | se abre/cierra un modal | ModalVisibilityGate, InteractionPromptView, CameraInputBlocker, ArchitectSubtitleView, InputHintView (sólo Popped) |
| `HidingEvents.OnEntered/OnExited` | el player entra/sale de un escondite | HidingOverlayView |
| `HUDMessageEvents.OnAlert` | `ShowAlert`: las líneas del Arquitecto con `alert`, y `SafeZoneAlert` al entrar al Hub | HUDAlertView |
| `ConsoleEvents.OnCommentPosted` | `ConsoleCommentDirector` escribe un comentario | ConsolePopupView, ConsoleLog |
| `LedgerEvents.OnZoneDiscovered` | `LedgerModel.Discover`: una zona nueva (su id) | — |
| `LedgerEvents.OnLedgerChanged` | `LedgerModel`: zona, objeto agarrado o perdido | — |
| `PuzzleCaptureRestart.RewardLost` | Una captura se lleva la recompensa de un puzzle | LedgerModel (vuelve a AWAITING) |
| `CameraAreaZone.OnCurrentLabelChanged` | cambia el área en la que está el jugador | ConsoleCommentDirector |
| `PlayerCameraFeed.OnReadoutDocked` | la intro de un módulo aterrizó en el botón DEVICE.EXE de la barra (sólo si hay barra) | DeviceTaskButton |
| `InventoryEvents.OnInventoryToggled` | `InventoryManagerUI` abre / cierra | FeedTaskButton, LedgerTaskButton, DeviceTaskButton, PlayerCameraFeed (la intro del módulo espera al cierre) |

**Presenters de resultado.** `GameResultManager.ReportWin` y `ReportGameOver` marcan el resultado
como reportado y, si hay un presenter registrado (`WinPresenter` / `GameOverPresenter`), le dejan
correr su plano antes de disparar `OnGameResult`. Hoy `EscapeSequenceDirector` registra el de Win (el
portón que se cierra) y `ModuleExplosionSequence` el de GameOver (la explosión); sin presenter el
resultado sale en el acto. La victoria de gameplay la reporta `WinTrigger` (en `WIRED_Zona1_Blockout`).

### Timer del módulo

La ventana Win95 del timer (`ModuleTimerHUDView`, arriba a la izquierda con el anillo) **se eliminó el
26/09**. El tiempo del módulo ahora lo muestra la cámara del jugador, quemado en la imagen abajo a la
izquierda: `00:00` hasta que arranca un módulo, y al arrancar se escribe `M1:IN PROGRESS`, el tiempo sube
de 00:00 al del módulo y sigue la cuenta regresiva (`DISARMED` / `FAILED` al terminar). Como hacía la
ventana, el tiempo avisa: ámbar con un cuarto del tiempo del módulo, rojo con un décimo, y rojo titilando
en los últimos 30 s (`FAILED` queda rojo). Ver `docs/Materials-System.md` §7.3.

Queda en `HUDCanvas.prefab` el objeto `ModuleTimerBeeper`: bipea desde que arranca el módulo, lento al
principio y cada vez más rápido (curva en `BeepCadence`, `Scripts/Utils`): un bip cada 10 s fijo (hasta el 26/10 eran 30 s que bajaban en
línea recta a 10 s) hasta el ámbar de la lectura, de 10 s a 5 s hasta el rojo, y de 5 s a 0.5 s en forma
exponencial hasta los últimos 10 s, donde queda en 0.5 s con el clip urgente. El ámbar y el rojo salen
de `SO_PlayerCameraFeed` (`WarningSecondsLeft` / `CriticalSecondsLeft`, los mismos umbrales que
`ModuleTimerStage`), así el color y el bip cambian de ritmo juntos. Cada bip se agenda a partir del
anterior; un salto de tiempo = un bip, no una ráfaga. Corre con `OnTimerTick`, así que se calla solo
cuando el timer está frenado.

### Skill check (Puzzle Central 2)

`SkillCheckCanvas.prefab` en `LevelUI`, manejado por el objeto `SkillCheckController`. Estilo Dead by
Daylight: en cada intento aparece la zona en un lugar sorteado (`zoneSectors` con peso) y la aguja da
**una** vuelta desde las 12. Cada check tiene un solo intento: [E] en la zona acierta y pasa al
siguiente, y en su franja inicial "perfect" además devuelve tiempo al módulo. Fuera de la zona, o sin
apretar, resta tiempo y **corta la secuencia en el acto**: el overlay muestra el MISS durante
`resultHoldTime` y se cierra, y hay que volver a usar el panel, que arranca desde el primer check. Hay
que acertarlos todos seguidos. Todo el tuning está en `SO_SkillCheckData` (`ScriptableObjects/Puzzle2/`);
en `SO_SkillCheck_Ventilation` el último check tiene 28° de zona (antes 24°, demasiado difícil).

- **MVC**: `SkillCheckModel` es estado puro (paso, zona, juicio de un ángulo), `SkillCheckView` sólo
  dibuja y `SkillCheckController` corre la secuencia con UniTask.
- **Modal que no pausa** (`PausesGame = false`, `CloseKey = Tab` si el asset permite abortar): el mundo
  sigue, TAB interrumpe y ESC abre la pausa encima. La aguja y las esperas corren en tiempo escalado y **sólo mientras es el modal de
  arriba**, así que la pausa o la cinemática de explosión la congelan en vez de gastar una vuelta.
- **Look**: ventana Win95 como el panel de secuencia (CRT, transición de señal sólo en la ventana,
  superficie animada). El dial usa `UIRingArc` con los fades
  de alfa (`startAlpha/endAlpha/outerAlpha/innerAlpha`): estela de radar detrás de la aguja, zona que
  se apaga desde el perfect y un brillo de fósforo en el centro.
- **API**: `Open(data, completed => …)` devuelve `false` si ya estaba abierto; el callback llega
  cuando el overlay se cerró (`true` = completó, `false` = falló un check, o se canceló por `Cancel()`,
  fin de la run o sesión nueva). **Prueba:** la `SkillCheck Test Area` de `TestIñaki` (la tecla F6
  de prueba se quitó el 2026-10-10).
- **Disparador en el mundo**: `SkillCheckPanelInteractable` con un `SO_SkillCheckPuzzleData` (puzzle id +
  secuencia). Al completar llama `PuzzleStateManager.SetPuzzleCompleted`, y el módulo cuyo
  `associatedPuzzleId` coincide (`M2_Chest` → `puzzle_central_piso2`) se resuelve. Fallar o cancelar no
  completa nada; el panel se puede volver a usar desde el primer check. Hoy sólo está colocado en `TestIñaki`.

### Interaction Prompt — ventana Win95 y tipos de mensaje

El prompt es una ventana chica al estilo Win95 (`Window` con `UIBevelFrame` Raised, barra de título, fondo
animado) con una línea de comando de fósforo adentro: `> TEXTO_`, en mayúsculas, tipeada con
`TMPTypewriterReveal` y con un cursor `_` que parpadea en rojo (`#CC1A1A`, el acento del tema).

Muestra **dos tipos** en el mismo slot, cada uno ligeramente distinto:

| Tipo | Título | Slot izquierdo | Entrada |
|---|---|---|---|
| Común (puertas, válvulas, paneles, notas) | `C:\WIRED\INTERACT.EXE` | keycap `E` | desde abajo |
| Ítem (recoger / insertar) | `C:\WIRED\ITEM.DAT` | keycap `E` + pozo Sunken con el ícono del ítem | desde abajo |

- El tipo lo declara el interactable con la interfaz **opcional** `IPromptPresentation` (`Kind` + `PromptIcon`).
  Hoy la implementan `PickupInteractable` y `SocketInteractable`; lo que no la implemente es Común.
- El prompt sólo describe lo que estás mirando. Lo que el juego dice sobre una interacción (una llave
  usada, un ítem que entró al inventario) va al feed de notificaciones de abajo: compartiendo este slot,
  el prompt de lo siguiente que mirabas lo pisaba al instante.
- El estado "info" (`GetInfoText`) conserva el tipo pero va en gris y sin tecla.
- **La barra de título NO lleva `UIThemeApplier`**: la pinta la view según el tipo, y un applier la
  repintaría en `OnEnable`. El resto del prompt sí se tiñe con sus propios `UIThemeApplier`.

### Notificaciones de interacción

`HUDCanvas.prefab` → `InteractionFeed` (`InteractionNotificationFeed`): filas cortas apiladas arriba a la
derecha (anclado en -24, -24). Entra una fila por:

- `InventoryEvents.OnItemAdded` → `+ HUB KEY`, tanto si se levantó del mundo como si la dio un puzzle.
- `InteractionEvents.RaiseGlobalMessage(texto, segundos)` → cualquier mensaje de interacción:
  `USED THE HUB KEY` (la puerta al consumir la llave), `X left behind: hands full` (recompensa que no entra).

Reglas:

- **Máximo 3 a la vez**: la cuarta saca a la más vieja; las de abajo suben a ocupar el hueco.
- Cada una se va sola a los segundos (los del mensaje; 3 s las de ítem). El tiempo corre en **tiempo
  escalado y sólo sin modales abiertos**: lo que llega con el panel de secuencia o el inventario abierto
  espera ahí y hace su entrada al cerrarse. Las animaciones van en unscaled.
- `ModalVisibilityGate` en el root la oculta bajo cualquier modal.
- Las filas se clonan de `RowTemplate` (inactivo): la consola del input hint con barra de acento a la
  izquierda. Para cambiar el look se edita el template en el prefab, no el código.
- Las alertas de arriba al centro (`HUDAlertView`: las del Arquitecto y la de la zona segura) NO pasan por acá.

### Alertas arriba al centro (`HUDAlertView`)

`HUDCanvas.prefab` → `HUDAlert`: una línea corta de sistema que baja desde arriba, se tipea, espera y se
retira. De a una, en cola (quedan las 3 más nuevas). Se pide con `HUDMessageEvents.ShowAlert(texto,
segundos)`. Hoy la usan:

- **El Arquitecto**: el campo `alert` de cada línea de `SO_ArchitectLineBank` sale mientras suena la
  línea (`> M1 DISARMED`, `> {0} CRITICAL`…), como mucho `alertDuration` (3 s).
- **`SafeZoneAlert`**: `|| Safe Zone ||` cada vez que el player entra al Hub. Es un objeto de la escena
  del nivel (en Zona1, `Safe Zone Alert` bajo `---- SISTEMA ----`) y lee los mismos volúmenes que el
  Director (`NemesisSafeZones.Contains`, los `SafeZoneMarker`). La entrada cuenta en el borde del volumen
  y se rearma recién a `rearmDistance` (1.5 m) afuera, así no se repite en la puerta. Sólo mira mientras
  el player tiene control (sin pantalla de carga, cinemática, pausa, modal, despertar ni captura): si
  llega al Hub detrás de una de esas, la alerta sale cuando vuelve el control. Antes salía una sola vez,
  como `alert` de ARC_CTX_01; esa línea ya no la lleva, porque la primera visita la mostraba dos veces.

### HUD del escondite: overlay y medidor de aliento

Dos nodos de `HUDCanvas.prefab`, el prefab es la fuente de verdad de su layout:

- **`HidingOverlay` (`HidingOverlayView`)**: lo que el player ve del escondite desde adentro, a
  pantalla completa y **debajo** del resto del HUD (viñetas, alertas y medidor se dibujan encima).
  Entra y sale con `HidingEvents.OnEntered` / `OnExited` (0.35 s / 0.25 s, en unscaled) y nunca toma
  clicks.
  - **Un hijo por tipo de escondite** (`Locker`, `UnderTable`, `Container`): un `RawImage` a pantalla
    completa sin textura, con el material del look, y un `HidingOverlayLayer` que dice a qué
    `EHidingSpotType` responde. La view no arma nada: busca esas capas y funde la que corresponde. Un
    tipo nuevo es un hijo nuevo con su material, sin código; si falta la capa de un tipo, avisa por
    consola al esconderse y no muestra nada.
  - **El look es el material** (`Art/Materials/UI/UI_HidingLocker`, `UI_HidingUnderTable`,
    `UI_HidingContainer`): bloque de rejillas estampadas en la puerta del locker; tapa, faldón y patas
    con volumen bajo la mesa; puertas corrugadas con la abertura entre las dos en el contenedor (un
    décimo del ancho de la pantalla: el más cerrado de los tres). Formas, proporciones y colores se
    tocan ahí. Como el HUD es Overlay y se dibuja después del pase PSX, el shader trae su propio
    pixelado: **tonos planos con borde duro sobre la grilla PSX, sin dither** (ver
    `docs/Materials-System.md` §7.4). Lo que tapa es opaco y lo abierto se ve limpio: sobre el cuarto
    hay, a lo sumo, una banda plana de sombra.
  - **El fundido es el alfa de toda la capa, en escalones** (`Fade Steps` en el material, 5; en 1 es
    suave). No hay dissolve por celdas.
  - **Sigue a la cámara**: al girar adentro del escondite el look se desliza en contra, como algo fijo
    en el mundo. Cuánto, por capa: `Look Parallax` (0 = pegado a la pantalla, 1 = fijo en el mundo;
    locker 1, mesa 0.8, contenedor 0.6). Entra quieto y empieza a seguir cuando terminó el fundido
    (`lookEaseSeconds`). Además deriva apenas solo (`swayAmplitude`); no es el aliento.
  - **Preview sin Play**: en `HidingOverlayView`, `Preview In Edit Mode` + `Preview Type` (+
    `Preview Look Degrees` para girar la cámara y `Preview Fade` para ver el fundido). Sólo mueve el
    alfa de un `CanvasRenderer`, que no se serializa. **Destildarlo al terminar**: si queda tildado en
    el prefab, el look tapa la Game view fuera de Play (en Play no hace nada).
  - No escribe materiales ni assets, ni en Play ni en edición: el fundido es el alfa del
    `CanvasRenderer` y la mirada es el global de shader `_HidingOverlayLook`.
- **`BreathMeter` (`BreathHoldMeterView`)**: mini ventana Win95 abajo a la izquierda, anclada a un
  punto en **(50, 96)** (adentro del visor, por encima de la lectura de la cámara), de 312×72. Se ve
  mientras el player está en un escondite (`CurrentHidingSpot`) y no está deshabilitado. Sólo dibuja: el
  estado escondido es dueño del aliento y del ruido.
  - **Arriba**, el prompt fijo `[F] HOLD BREATH` (`PromptText`) y a la derecha una palabra de estado
    (`StatusText`). La tecla sale del binding de `GameInput.HoldBreath` para el dispositivo en uso
    (`InputHintEvents.BindingLabel`, igual que el input hint) y cambia en vivo entre teclado y gamepad.
    El prompt nunca se apaga: se puede volver a aguantar en cualquier punto de la recuperación.
  - **Abajo**, el `Gauge`: la barra de progreso Win95 de la pantalla de carga (pozo hundido +
    `UIBlockFill`, 10 bloques de 24 con 4 de hueco). Drena **continuo**, no de a bloque: la view mueve
    `anchorMax.x` de `Fill`, que lleva un `RectMask2D` y recorta los bloques en el borde del aire
    (`PlayerStateManager.BreathAir`).
  - **Estados**, que se distinguen sin leer:

    | Estado | Barra | Texto | Ventana |
    |---|---|---|---|
    | Lista | llena, `TextSecondary` | vacío | atenuada a `idleAlpha` (0.75) |
    | Aguantando | drena, `TextPrimary` | `HOLDING` | al 100 % |
    | Poco aire (< `lowAir` 0.3) | Accent, parpadea de 2 a 3 Hz | `HOLDING` | lavado rojo al ritmo del parpadeo |
    | Sin aire (exhalación forzada) | Accent, parpadea | `OUT OF AIR` parpadeando 1.4 s | flash rojo que se apaga en 0.5 s |
    | Soltó la tecla | `TextMuted` | `EXHALE` 0.7 s | flash blanco corto |
    | Recuperando | se rellena, `TextMuted` | `RECOVERING` | flash blanco al llenarse |

    El rojo (Accent) aparece sólo cuando el aire se acaba o se acabó, nunca en reposo. El texto nunca va
    en rojo: el color lo lleva la barra y las líneas quedan blancas para leerse encima del flash
    (`Flash`, un `Image` detrás del texto que pinta la view).
  - El aire se **pollea** de `PlayerRegistry.Current` en `Update` porque no tiene evento; la exhalación
    sí lo tiene (`PlayerStateManager.OnBreathExhaled`, el mismo que dispara el jadeo de
    `HiddenBreathing`) y es lo que arranca los golpes de `EXHALE` / `OUT OF AIR`.
  - Todo corre en unscaled. Los golpes y el parpadeo se congelan mientras
    `PauseManager.IsGameplayInputBlocked`, igual que el aliento; el fade de la ventana no.
  - El root lleva un `ModalVisibilityGate` sobre su propio `CanvasGroup` y la view fadea el de la
    ventana, así no se pelean por el mismo alfa. `Blocks`, `Flash`, `PromptText` y `StatusText` **no**
    llevan `UIThemeApplier`: los pinta la view, y un applier los repintaría en `OnEnable`.
  - Todos los tiempos, opacidades y textos están en el inspector de `BreathMeter`, con tooltip. Los
    colores salen de `SO_UIThemeConfig`.

---

## 12. Referencias en código

Para entender un pattern específico, leer estos archivos como modelo:

- **Controller persistente con static Instance + IModalUI cuyo `PausesGame` depende de cómo se abrió**: `DocumentReaderController.cs` — la misma modal congela el juego en modo lectura y lo deja correr en lectura in situ. Las flags de `IModalUI` son propiedades, no constantes: el `UIStateManager` las relee en cada Push/Pop.
- **Controller con InjectDependencies + apertura por evento estático**: `WinController.cs`, `ResultScreenController.cs`.
- **Presentación por datos en vez de por subclase**: `ResultPresentation.cs` — un preset serializado por `GameState` en lugar de un controller por pantalla.
- **Model con snapshot/revert + PlayerPrefs**: `SettingsModel.cs`.
- **View con sub-views y re-emisión de eventos**: `SettingsView.cs`.
- **Vista permanentemente activa con CanvasGroup.alpha**: `InteractionPromptView.cs`.
- **HUD overlay que se congela con timeScale=0**: `VignetteChaseView.cs`, ya borrada (animaba el alfa en su propio `Update` con `Time.deltaTime`; el `Fade()` del base es unscaled).
