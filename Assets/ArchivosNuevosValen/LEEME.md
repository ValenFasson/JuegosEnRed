# Valen Shooter — v4 (sin modificar ramas ajenas)

Base: Unity 6000.3.11f1, PUN 2.55, Input System, TMP. Reemplaza todos los ZIP anteriores. El paquete contiene exclusivamente archivos nuevos bajo `Assets/valenShooterChanges`. No requiere aplicar parches, ni fusionar ramas ajenas para probarlo. No contiene assets de Photon Voice ni escenas/prefabs ya creados. Ver `INTEGRACION.md` para los contratos con el equipo. No se compiló en Unity ni se probaron conexiones reales desde este entorno.

## 1. Preparar escena (modo autónomo, recomendado ahora)

1. Extraer `Assets/valenShooterChanges` en la raíz del proyecto. Si ya hubiera una versión anterior, retirar sus scripts duplicados antes de importar. No modificar archivos de otras carpetas.
2. Crear `Assets/valenShooterChanges/Scenes/ShooterTest.unity`. Crear suelo con collider (24x24 aprox.), paredes y Directional Light. Eliminar la Main Camera y su AudioListener de la escena: el jugador local proporciona los suyos. No utilizar los bootstraps del Prop Hunt ni CounterLike.
3. Crear un vacío `SpawnPoints` con cuatro hijos vacíos. Posiciones `(−7,1.05,−7)`, `(7,1.05,7)`, `(−7,1.05,7)`, `(7,1.05,−7)` para cápsula de altura 2, centro 0 y suelo y=0. Orientarlos hacia el centro, solo yaw; ajustar si cambia geometría. Mantener el mismo orden en todos los clientes.

## 2. Crear prefab autónomo

Crear `ShooterPlayer` desde cero (por ejemplo, raíz vacía con mesh de cápsula hijo Body sin collider propio, o duplicar la geometría/cámara de Hunter o Parcial2Player **sin sus scripts**). Guardar en `Assets/valenShooterChanges/Resources/ShooterPlayer.prefab`. No utilizar una variante que herede componentes de otro prefab. No dejar arma, salud, HUD, movimiento, cámara o scripts de prueba ajenos en el prefab autónomo. Se puede reutilizar exclusivamente la presentación visual, materiales y jerarquía de cámara. No tocar el original.

Raíz:
- Transform escala `(1,1,1)`, posición `(0,0,0)`; Rigidbody: Use Gravity=true, Is Kinematic=true, Interpolate=Interpolate, Freeze Rotation X/Z. CapsuleCollider: Height=2, Radius=0.5, Center=(0,0,0), Is Trigger=false. Si duplicás una geometría distinta, adaptar collider y spawns.
- PhotonView: Ownership Transfer=Fixed, Observable Search=Manual, Observed Components=[PhotonTransformViewClassic], Synchronization=Unreliable On Change. PhotonTransformViewClassic: Synchronize Position/Rotation=true; Teleport Enabled=true, distancia 3; no sincronizar escala. Usar una sola PhotonView en raíz.
- ShooterPlayer: Look Pivot=LookPivot, Player Camera=PlayerCamera (Camera), Audio Listener=PlayerCamera (AudioListener), Hide Local Body=true. No dejar otro script controlando la física o cámara.
- TemporaryShooterMovement: Move Speed=5, Mouse Sensitivity=0.1, Enable Test Elimination=true. Este movimiento es solo para validar rondas; no incluye salto/slide ni armas.

Hijos:
- Body: mesh visible (cápsula, quitar su collider si se creó como primitive; solo collider raíz). Opcional Head visual.
- LookPivot: localPosition `(0,0.65,0)` si la raíz es centro de cápsula 2. PlayerCamera hijo, localPosition cero, localRotation identidad, Camera y AudioListener inicialmente desactivados. El script los habilita exclusivamente en el propietario local, incluso si muere. Si se reutiliza AimCamera, asignar su Transform como Look Pivot, sin necesidad de crear otro objeto.

No arrastrar el prefab a la escena: Photon lo instancia por nombre de Resources.

## 3. Managers

Crear vacío `ShooterSystems` con:
- `RoundManager`: Use Combat Health=false; Countdown Seconds=5; Intermission Seconds=4; Spawn Points=4, arrastrar Spawn01–04. No asignar RoundState ni RoundCombatContext como componentes.
- `ShooterSession`: Rounds=RoundManager; Room Name=`Valen-ShooterTest-v4`; Game Version=`shooter-dev-4`; Max Players=2 (4 para FFA); Nickname vacío; Player Prefab=`ShooterPlayer` (string, sin `.prefab`). Bootstrap temporal, no usar junto a otro gestor de conexión.
- `RoundHud`: Rounds=RoundManager, Session=ShooterSession, Status=Status TMP Text de Canvas.
- `RoomTextChat`: Input=ChatInput, History=History, History Scroll=ChatPanel (ScrollRect). Opcional si solo se prueba rondas/voz. Si se omite, no agregar el componente y no crear UI de chat.

AppId Realtime válido en PhotonServerSettings. El bootstrap usa una copia de AppSettings con versión propia; no escribe el asset. Ambos clientes deben tener el mismo AppId, región, versión, sala y configuración de escena. Si usan regiones automáticas distintas, elegir la misma región de pruebas. No iniciar esta escena con una conexión Photon existente.

## 4. UI de prueba

Crear Canvas `ShooterHUD` (Screen Space - Overlay), EventSystem con InputSystemUIInputModule. Crear StatusPanel/Status (TMP Text). Para chat: ChatPanel con ScrollRect, Viewport con RectMask2D, History con TextMeshProUGUI + ContentSizeFitter (Vertical Fit=Preferred Size); anclar History arriba, asignar Viewport y Content del ScrollRect, desactivar Horizontal. Crear ChatInput (TMP_InputField de una línea) como hijo del Canvas, fuera de History. Mantener ChatInput asignado aun si el script lo oculta en Awake. Si TMP pide recursos esenciales, importarlos. El HUD propio muestra fases, vivos y puntos. No utilizar scripts de UI de compañeros para esta prueba.

## 5. Voice global (configuración nativa, sin script innecesario)

Photon Voice 2 con integración PUN debe instalarse previamente. Revisar compatibilidad con PUN 2.55 y no duplicar el SDK existente. Configurar AppId Voice del equipo en PhotonServerSettings; no hardcodearlo. No añadir PhotonVoiceView al jugador. Según documentación oficial de Photon, PrimaryRecorder permite una voz sin vincular al avatar.

1. Crear `VoiceSystem` vacío, agregar `PunVoiceClient`. Una instancia por cliente. Activar Use Pun App Settings, Auto Connect And Join, Auto Leave And Disconnect y Use Primary Recorder.
2. Crear hijo `Recorder` con Recorder: Source Type=Microphone, Record When Joined=true, Transmit Enabled=true, Voice Detection opcional. Asignarlo a Primary Recorder de PunVoiceClient. Usar auriculares, permitir micrófono. Silenciar mediante Transmit Enabled=false si hace falta.
3. Crear `GlobalVoiceSpeaker` con Speaker y AudioSource, Spatial Blend=0, Play On Awake=false. Guardar en `Assets/valenShooterChanges/Prefabs/GlobalVoiceSpeaker.prefab`, asignarlo en Speaker Prefab de PunVoiceClient, quitar la instancia de la escena. No añadir AudioListener al speaker.
4. No apagar VoiceSystem ni AudioListener local al morir, al terminar ronda o partida. Voice sigue a la sala PUN; si una futura rotación sale de la sala o recarga escena, se deberá conservar/recrear la conexión de voz según el flujo de sesión del equipo. La continuidad dentro de una partida no requiere un script propio. Proximidad no implementada.

Referencias: https://doc.photonengine.com/voice/v2/getting-started/voice-for-pun ; https://doc.photonengine.com/voice/v2/getting-started/recorder .

## 6. Jerarquía antes de Play

```
ShooterTest
├── TestArena
│   ├── Floor
│   ├── Walls
│   └── Cover (opcional)
├── Directional Light
├── SpawnPoints
│   ├── Spawn01
│   ├── Spawn02
│   ├── Spawn03
│   └── Spawn04
├── ShooterSystems [RoundManager, ShooterSession, RoundHud, RoomTextChat]
├── ShooterHUD [Canvas]
│   ├── StatusPanel
│   │   └── Status
│   ├── ChatPanel [ScrollRect]
│   │   └── Viewport
│   │       └── History
│   └── ChatInput
├── EventSystem [InputSystemUIInputModule]
└── VoiceSystem [PunVoiceClient] (después de instalar Voice)
    └── Recorder [Recorder]
```

```
ShooterPlayer.prefab (Resources, fuera de escena)
├── raíz [Rigidbody, CapsuleCollider, PhotonView, PhotonTransformViewClassic,
│          ShooterPlayer, TemporaryShooterMovement]
├── Body [MeshRenderer, MeshFilter]
└── LookPivot
    └── PlayerCamera [Camera, AudioListener]
```

Al entrar a sala aparecen ShooterPlayer(Clone) por cliente; Voice crea speakers según llegan streams. No duplicar managers.

## 7. Prueba breve

1. Compilar y ejecutar Test Runner > EditMode > Shooter.Rounds.Tests (13 tests definidos, no ejecutados aquí). Revisar Console.
2. Incluir ShooterTest en Build Profiles y generar build; abrirla junto al Editor o usar Multiplayer Play Mode. Con un jugador, Waiting; con dos, Countdown 5s. Movimiento bloqueado hasta Playing.
3. WASD y mouse, K = muerte propia. Un punto al superviviente. Esperar 4s: nueva ronda, ambos reaparecen; llegar a 5: MatchEnded. K está desactivada fuera de Playing. Con tres jugadores, la primera muerte no finaliza la ronda.
4. T abre chat; Enter envía; Escape cancela. Verificar texto en ambos clientes y comunicación al morir. Para Voice, probar transmisión antes, durante y después de una eliminación, y al finalizar partida; preferentemente usar dos dispositivos/auriculares.
5. Probar desconexión de Master con tres jugadores y comprobar fase/puntos. Con dos, el restante gana la ronda si estaba Playing y queda esperando otro jugador salvo que gane la partida. El bootstrap usa PlayerTtl=0; no implementa reconexión.

## 8. Pasar a combate real (solo cuando el compañero implemente el contrato)

No intentar validar vida/armas reales hasta que el responsable implemente `IRoundCombatHealth` y `RoundCombatContext` según INTEGRACION.md. No se incluye ni se debe aplicar parche. La escena autónoma no requiere sus cambios.

Una vez acordado: duplicar el prefab `Parcial2Player` actualizado a `Resources/ShooterCombatPlayer.prefab` dentro de nuestra carpeta; mantener PlayerHealth, GunCombatAuthority, PlayerWeaponController y referencias de armas/hitboxes; retirar de la copia NetworkFirstPersonController, PlayerCamera y CounterLikeRotationStabilizer, agregar ShooterPlayer y TemporaryShooterMovement como arriba (Look Pivot=AimCamera, Camera y AudioListener del mismo objeto). Desactivar Enable Test Elimination. RoundManager.Use Combat Health=true; ShooterSession.Player Prefab=`ShooterCombatPlayer`, Room Name=`Valen-ShooterCombat-v4`. La conexión se rechaza si falta la interfaz. Durante Countdown espera hasta que el Master y el dueño local confirmen el reset de combate y el spawn. Si el temporizador llega a 0 y falta preparación, no empieza el combate. Esto es intencional, no se soluciona cambiando la duración.

Los scripts de compañeros, sus ramas, prefabs y escenas originales no se modifican. No se implementa aquí el lobby final, la rotación efectiva de mapas, reconexión, pickups, escudo, cura, armas ni proximidad. El paquete es base de rondas y prueba de comunicación, no una build completa del shooter.
