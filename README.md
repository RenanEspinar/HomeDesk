<p align="center"><img src="assets/HomeDesk.png" width="112" alt="HomeDesk"></p>

<h1 align="center">HomeDesk para Windows</h1>

<p align="center"><a href="https://github.com/RenanEspinar/HomeDesk/releases/download/v0.7.0-preview/HomeDesk-Setup.exe">Descargar instalador x64</a> · <a href="https://github.com/RenanEspinar/HomeDesk/releases/download/v0.7.0-preview/HomeDesk-0.7.0-portable-win-x64.zip">Versión portátil</a> · <a href="https://github.com/RenanEspinar/HomeDesk/releases/tag/v0.7.0-preview">Verificación SHA-256</a></p>

Abrí tu dashboard de Home Assistant al iniciar Windows. Desde el menú lateral de la app, **HomeDesk** reúne las opciones del equipo. También podés usar **Ctrl + ,** para configurar sensores, avisos y controles. **F11** alterna la pantalla completa.

**0.7.0 Preview** · La aplicación y el instalador aún no tienen firma digital de editor. Descargalos únicamente desde las publicaciones de RenanEspinar/HomeDesk. Cerrá la versión anterior desde la bandeja antes de actualizar.

Panel de Home Assistant y sensores para una PC o portátil. Versión preliminar independiente para Windows 10 2004 o posterior y Windows 11, x64. Sin relación oficial con Home Assistant. No requiere HomeCar, MQTT ni una instalación local de .NET.

## Encendido por red · 0.7

En **Ctrl + , → Estudio → Encendido**, elegí Ethernet (WoL) o Wi-Fi (WoWLAN). El asistente lee MAC, IPv4 y prefijo, calcula la dirección de difusión y consulta Magic Packet, los estados de suspensión, dispositivos configurables, dispositivos habilitados y la última reactivación. No modifica Windows ni la BIOS. «Sin datos» o «No figura» no descartan compatibilidad. Puede haber dispositivos virtuales o nombres distintos entre el controlador y powercfg.

1. Usá una tarjeta física conectada a la misma red local que Home Assistant. Reservá la IP en el router y verificá que la MAC siga siendo la misma si Windows usa direcciones aleatorias. Revisá la configuración de reactivación en UEFI y en el controlador. No abras puertos en Internet.
2. Elegí **Guardar paquete YAML**. Por defecto el envío es solo de encendido. Para solicitar apagado desde el interruptor, marcá la opción e ingresá la acción exacta `notify.mobile_app_...` de esta PC. Requiere avisos conectados, permiso de energía en Centro rápido y confirmación local. El archivo contiene IP y MAC, sin credenciales.
3. Copiá el YAML a `config/packages/` en HA. Si todavía no usás paquetes, incorporá `packages: !include_dir_named packages` dentro de la sección `homeassistant:` en configuration.yaml. Si ya los usás, respetá tu estructura existente. Reemplazá el paquete anterior de esta PC al cambiar de adaptador. Verificá la configuración y reiniciá HA.
4. Buscá el botón **Despertar** y el interruptor **HomeDesk** con el nombre de tu PC. El botón siempre envía el paquete, incluso si el ping se equivoca. El interruptor usa ping desde el servidor. Un firewall que bloquee ICMP, un host sin ping o un equipo que siga respondiendo suspendido pueden dar un estado incorrecto.
5. Con la laptop enchufada, suspendela y pulsá Despertar desde el teléfono. Consultá **Actualizar diagnóstico** al volver. Probá hibernación y apagado por separado. La red debe permitir difusión UDP 9. WoWLAN depende del firmware, del controlador y de que la tarjeta siga asociada. No se garantiza encendido desde apagado completo.

[Integración Wake on LAN](https://www.home-assistant.io/integrations/wake_on_lan/) · [Diagnóstico de energía en Windows](https://learn.microsoft.com/windows-hardware/design/device-experiences/powercfg-command-line-options)

## Dashboard · 0.6

Si ya vinculaste la PC, HomeDesk abre el dashboard sin barras propias. Los perfiles de 0.5 se conservan. El primer inicio sin vincular muestra la configuración. La sesión de Home Assistant se conserva en WebView2 por perfil. Si pide credenciales, iniciá sesión. La opción de acceso automático con token sigue siendo voluntaria y solo para HTTPS.

- Abrí **HomeDesk** en el menú lateral de Home Assistant o usá **Ctrl + ,**. La app muestra el configurador local con sensores, avisos, Estudio y Centro rápido. **Ir al dashboard** vuelve al panel. El acceso se añade solo dentro de esta app y puede depender de la versión del menú de HA.
- En la bandeja de Windows podés abrir el dashboard, la configuración o el Centro rápido, ocultar HomeDesk o salir. El arranque en bandeja respeta esa opción.
- **F11** alterna pantalla completa. **Esc** sale. Podés elegir cómo iniciar y recordar la última vista en Configuración → Dashboard. Se guardan rutas de Lovelace y paneles personalizados con guion, sin parámetros ni fragmentos.
- Si falla la navegación, revisá la conexión y volvé a pulsar **Ir al dashboard**. Siempre podés abrir los ajustes desde la bandeja.

## Instalación y verificación

1. Descargá el instalador o el ZIP portátil y SHA256SUMS.txt desde la misma publicación. Compará el resultado de `Get-FileHash .\HomeDesk-Setup.exe -Algorithm SHA256` con el valor del instalador en ese archivo. Para la versión portátil usá el nombre del ZIP. No desactives las protecciones de Windows.
2. Ejecutá el instalador en tu perfil o extraé el ZIP completo y abrí **HomeDesk.exe**. Usá una sola modalidad a la vez.
3. El dashboard necesita [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/). Podés revisar las métricas locales antes de vincular el equipo.
4. Escribí la URL base sin /lovelace ni rutas. Preferí HTTPS con certificado válido. HTTP solo se habilita manualmente para IPv4 privada o loopback y transmite datos y credenciales en claro. No uses HTTP en redes compartidas o remotas.
5. **Ir al dashboard** inicia la sesión web normal de Home Assistant. Solo permite navegación en el mismo origen. No admite proveedores de inicio de sesión externos, ventanas emergentes, descargas ni permisos web. Por defecto la sesión web es independiente de los sensores.

## Agregar el dispositivo

En el servidor debe estar activa la integración [Mobile App](https://www.home-assistant.io/integrations/mobile_app/), incluida con default_config. Si la desactivaste, agregá `mobile_app:` a configuration.yaml y reiniciá Home Assistant.

- En Home Assistant → Perfil → Seguridad, creá un **token de acceso de larga duración** exclusivo para este registro. Usá una cuenta sin privilegios de administrador cuando sea posible. Nunca pegues ese token en el repositorio, tickets ni capturas.
- Elegí un nombre único para el equipo, pegá el token en HomeDesk y presioná **Vincular y compartir sensores**. El registro de sensores no guarda el token. Podés revocarlo si solo usás sensores. Si activás el canal de avisos, su token debe permanecer vigente.
- En Ajustes → Dispositivos y servicios → Mobile App, buscá el equipo por su nombre. Esperá hasta dos ciclos si el servidor todavía está preparando el registro. Los identificadores de las entidades dependen del nombre y de tu instancia.
- **A bandeja** mantiene la aplicación activa. Doble clic en el icono para volver. Cerrar la ventana finaliza los envíos. No hay servicio oculto y el inicio automático es opcional.

## Estudio → Más · 0.5

Vinculá el equipo y activá los avisos antes de configurar los controles. Activá solo los permisos que vayas a usar.

- **Panel.** El acceso automático entrega el token de avisos al panel HTTPS vinculado. Habilitalo únicamente si confiás en el servidor, sus recursos y todas las tarjetas personalizadas. Para invalidar el token revocalo en tu perfil de Home Assistant.
- **Avisos.** La versión instalada admite avisos nativos simples. Usá el mismo `data.tag` para reemplazar un aviso o el mensaje `clear_notification` con ese tag para retirarlo. Con `actions: [{action: REPLY, title: Responder}]` dentro de los datos del aviso aparece un cuadro de texto. El evento `mobile_app_notification_action` incluye `reply_text`.
- **PC.** Podés compartir IP local, adaptador, bloqueo y pantalla. Los atajos globales combinan modificadores con letras, números o F1–F12. Las reglas admiten hora local (`@time`, HH:mm), bloqueo, pantalla, umbrales numéricos, una condición adicional y un intervalo mínimo entre ejecuciones. Para climatización usá la unidad configurada en HA.
- **Programas y sensores.** Autorizá cada archivo en la PC. Los comandos `launch` y `close` reciben un alias en `value`. El cierre solicita cerrar la ventana principal. Los sensores PowerShell ejecutan archivos locales de confianza con tus permisos, sin aislamiento. Devolvé una línea de hasta 200 caracteres en menos de 4,5 s. Volvé a autorizar los archivos cuando cambie su contenido.
- **Copia de ajustes.** Incluye favoritos, cámara, timbre, reglas, atajos e intervalo. Revisá el texto y las entidades antes de restaurar. No incluye credenciales, permisos ni archivos autorizados.

### Audio y voz

Activá el permiso de lectura para probar la voz de Windows desde Herramientas de desarrollador → Acciones. Reemplazá el nombre de la acción por el que corresponda a tu PC.

```yaml
action: notify.mobile_app_mi_pc
data:
  message: homedesk
  data:
    homedesk_command: tts
    value: "Llegó alguien a la puerta"
```

Para crear el reproductor, guardá la acción del equipo, habilitá los datos multimedia y exportá el YAML. Copialo en `config/packages/`. Agregá `packages: !include_dir_named packages` dentro de la sección `homeassistant:` de configuration.yaml sin duplicarla. Validá la configuración y reiniciá HA. Habilitá multimedia en Centro rápido y volumen en Mi PC. El cambio de salida afecta a toda la sesión y depende de Windows.

Solo el estado multimedia usa MQTT opcional (TLS, puerto 8883) con retorno a WebSocket ante errores de conexión. Verificá que HA esté suscrito al mismo broker. Los comandos siguen usando Mobile App. Al cerrar HomeDesk puede quedar visible el último estado.

### Métricas antes de iniciar sesión

En Windows PowerShell 5.1 como administrador, desde la carpeta verificada del programa, ejecutá `.\Metrics.ps1`. Usá HTTPS y un token temporal de una cuenta dedicada. Revocalo después del registro. El servicio HomeDeskMetrics usa LocalService y envía métricas cada minuto como dispositivo separado. No abre el panel ni ejecuta controles interactivos. Para retirarlo usá `.\Metrics.ps1 -Remove` y borrá el registro adicional en HA. El servicio conserva su propia copia del ejecutable y se actualiza por separado.

## Estudio · 0.4

Abrí **Estudio** desde la barra superior. Activá los avisos en **Mi PC** para las funciones que consultan o controlan Home Assistant. Empezá por un perfil de prueba sin permisos de administrador.

**Servidores.** Podés guardar seis perfiles aislados. El primero conserva los datos de 0.3. Cambiar de perfil reinicia la aplicación y detiene las lecturas, reglas y avisos del anterior. Solo uno está activo. En un perfil vacío vinculá la PC como de costumbre. Cada perfil tiene su propio webhook, almacenamiento del navegador, historial, reglas y preferencias. El inicio automático de Windows se aplica al programa completo.

**Reglas.** Seleccioná una fuente, un valor destino y una acción. Se evalúan hasta 12 reglas cada 5 segundos con el canal habilitado. El primer estado conocido solo sirve de referencia. La misma regla espera 30 segundos antes de volver a actuar. Eliminar una regla la desactiva. Evitá reglas circulares. Ejemplos:

| Fuente | Valor | Acción | Destino |
| --- | --- | --- | --- |
| binary_sensor.puerta | on | Avisar | Puerta abierta |
| @ac | off | Avisar | Estás usando batería |
| @full | on | Escena | scene.cine |
| @app | Teams | Encender | light.escritorio |
| binary_sensor.timbre | on | Cámara | Se usa la cámara configurada |

Usá el nombre exacto del proceso sin extensión. Para @app habilitá el sensor correspondiente en Windows. La acción Cámara necesita apertura automática en Centro rápido. Los cambios más breves que el sondeo pueden perderse. La aplicación no sustituye las automatizaciones de seguridad en el servidor.

**Luces.** Escribí el ID de una entidad light. Elegí solo brillo, RGB o blanco en kelvin. El brillo cero apaga la luz. El selector acepta 1500–10000 K, pero respetá los límites de tu lámpara. Los cambios se envían únicamente al pulsar Aplicar.

**Assist.** Instala reconocimiento de voz en español desde los idiomas de Windows y habilitá el micrófono para aplicaciones de escritorio. Pulsá Escuchar una frase. HomeDesk utiliza System.Speech local. Revisá la transcripción o escribí la instrucción y pulsá Enviar. Se manda el texto a la API de conversación de Home Assistant con idioma español. La respuesta se muestra en pantalla. Si tu equipo no incluye un reconocedor de escritorio compatible, usá el teclado. No hay escucha permanente.

**Historial.** Activá el almacenamiento en Estudio y guardá. Se conservan como máximo 40 avisos, con hasta 10 imágenes recientes, protegidos por DPAPI. Para las imágenes activá también las capturas y configurá la entidad de cámara local. Solo se toma una imagen al recibir el aviso si coincide con la entidad configurada. Se omiten URLs externas. Ejemplo:

```yaml
action: notify.mobile_app_mi_pc
data:
  title: Entrada
  message: Timbre activado
  data:
    homedesk_camera: camera.entrada
```

**Windows.** La monitorización de red calcula Mbit/s sumando interfaces Ethernet y Wi-Fi activas. Puede contar tráfico virtual y no mide velocidad de Internet. El sensor de aplicaciones comparte el nombre de proceso de la ventana en primer plano, nunca su título ni pulsaciones. Desactivado de inicio. Modo gaming suprime avisos ordinarios y cámaras automáticas cuando una ventana ocupa toda la pantalla. Sigue registrando avisos si habilitaste el historial. No silencia la confirmación de energía.

**Stream Deck y escritorios.** Activá los atajos en Estudio → Windows. En el software de Elgato elegí Sistema → Tecla de acceso rápido. Asigná Ctrl + Mayús + F1 hasta F6 según el orden de los favoritos. Cada tecla alterna el dispositivo compatible o muestra el sensor flotante. Con los mismos modificadores, F7 abre la cámara, F8 abre Estudio y F9 mueve los widgets al escritorio virtual de la ventana activa. Para probar F9, situate primero en una ventana normal del escritorio de destino. Se usan atajos de Windows, sin plugin de Elgato. Si hay conflictos con otra aplicación, Estudio muestra cuántos atajos se registraron.

**Instalación y actualización.** El instalador por usuario crea accesos directos y un desinstalador. No firma el ejecutable. Los datos de cada usuario se conservan al desinstalar. Para actualizar automáticamente, configurá el token de Actions en Centro rápido y activá la instalación al salir en Estudio → Windows. Cuando exista una versión numérica posterior, HomeDesk comprueba el ZIP contra GitHub y lo vuelve a verificar al cerrar. Solo en la ruta de instalación por usuario se lanza el instalador al salir. La nueva versión se abre manualmente. La integridad depende de la cuenta, el repositorio y su flujo de Actions. Dejá apagada la opción si no confiás en futuros cambios de main.

## Centro rápido

Para actualizar, cerrá la versión anterior desde la bandeja y extraé el nuevo ZIP en una carpeta estable. Se conserva la configuración. No ejecutes varias versiones a la vez.

**Configuración → Avisos y control → Activar avisos emergentes** conecta el canal con un token del mismo usuario que registró la PC. También habilita el acceso autenticado desde favoritos y cámaras. Usá HTTPS. Los controles remotos son opcionales.

Abrí **Centro rápido** en la barra superior. Completá los ajustes, desplazate hasta **Guardar cambios** y guardá antes de probar. El panel se cierra con Esc.

- **Favoritos.** Hasta seis entidades separadas por coma. Ejemplo: `sensor.temperatura, light.sala, switch.lampara`. **Flotar** crea un widget que se mueve desde el título. Los widgets duran hasta cerrar la ventana o cambiar la configuración. Únicamente luces, interruptores, ventiladores y booleanos admiten **Alternar**. Los estados se consultan cada 5 s mientras están visibles.
- **Cámara.** Guardá una entidad como `camera.puerta`. Probá **Ver cámara guardada**. HomeDesk pide MJPEG al proxy de tu Home Assistant. Si el servidor no lo admite intenta capturas cada 2 s. No guarda grabaciones ni acepta URLs de cámaras desde mensajes. Sin audio.
- **Regla local.** Seleccioná `binary_sensor.movimiento` y habilitá la apertura automática. Un cambio observado de off a on abre la cámara durante 30 s. El sondeo cada 5 s puede perder pulsos breves. Para un timbre usá la automatización de abajo. Al bloquear la sesión se cierran paneles y video.
- **Atajo.** Activá Ctrl + Alt + H para abrir y cerrar el centro. Si ya lo usa otra aplicación, el botón de la ventana sigue disponible.
- **Windows Hello.** Requiere Windows 11 y Hello configurado. Pedirá verificación al entrar al centro rápido y al panel web, alternar dispositivos, responder avisos y aprobar acciones de energía. No protege toda la aplicación. Los avisos y las cámaras automáticas pueden mostrar datos sin pedir verificación. No los habilites en pantallas compartidas si contienen información privada.
- **Inicio automático.** El ajuste registra el ejecutable actual para tu usuario de Windows, sin servicio. Desactivalo y reactivalo si movés la carpeta del programa.
- **Actualizaciones.** El botón Abrir GitHub permite una descarga manual. Para búsqueda al iniciar y cada 12 horas usá un token de GitHub de acceso específico a este repositorio con permiso Actions de lectura. Es independiente del token de Home Assistant. Se guarda con DPAPI. Consulta el último flujo exitoso de main y descarga únicamente versiones numéricas posteriores en `%LOCALAPPDATA%\HomeDesk\Updates`. Verifica SHA-256 contra el digest del artefacto. La instalación manual es la opción inicial. No reemplaza la firma de editor. **Quitar token** desactiva las consultas y elimina la copia local, pero no revoca el acceso en GitHub.

### Ejemplos de automatización

Reemplazá `mi_pc` y los identificadores de ejemplo por los de tu servidor. Este ejemplo usa el cambio detectado por Home Assistant y no depende del sondeo local.

```yaml
alias: Mostrar cámara al tocar el timbre
triggers:
  - trigger: state
    entity_id: binary_sensor.timbre
    from: "off"
    to: "on"
actions:
  - action: notify.mobile_app_mi_pc
    data:
      message: homedesk
      data:
        homedesk_command: camera
```

Los avisos con botones duran 30 s. Un clic genera el evento `mobile_app_notification_action` con `action`, `device_id` y `device_name`. No ejecuta instrucciones incluidas en el texto. Para probarlo, escuchá el evento en Herramientas de desarrollador → Eventos y enviá esta acción.

```yaml
action: notify.mobile_app_mi_pc
data:
  title: Puerta principal
  message: ¿Viste el aviso?
  data:
    actions:
      - action: HOMEDESK_SEEN
        title: Recibido
      - action: HOMEDESK_LATER
        title: Más tarde
```

Hasta tres botones. Usá identificadores simples y únicos. No se abren enlaces ni se interpretan comandos desde los botones. No uses el evento como única autorización para abrir cerraduras u otras acciones sensibles.

## Avisos emergentes y controles

1. Si ya usás 0.1, cerrá la aplicación anterior antes de abrir la nueva. Se conserva el registro de tu PC. En **Configuración → Avisos y control**, pulsá **Probar aviso** para ver una prueba local, sin consultar el servidor.
2. Para recibir mensajes, ingresá un token de larga duración del **mismo usuario** que registró el dispositivo. Usá una cuenta no administradora y HTTPS. Pulsá **Activar avisos emergentes** y esperá «Conectado». HomeDesk guarda el token protegido con DPAPI y mantiene abierto un WebSocket saliente. HTTP no cifra el token, las órdenes ni los mensajes.
3. Abrí Herramientas de desarrollador → Acciones en Home Assistant. Buscá la acción `notify.mobile_app_...` específica de tu PC. Sustituí `mi_pc` en los ejemplos. Si no aparece, recargá la página y comprobá Mobile App y el usuario.
4. Probá primero un mensaje con HomeDesk en la bandeja. El aviso aparece unos 9 segundos, se cierra con un clic y el aviso más reciente sustituye al anterior. No es una notificación persistente del centro de actividades. No se almacenan mensajes pendientes mientras la aplicación está desconectada.

```yaml
action: notify.mobile_app_mi_pc
data:
  title: "Puerta principal"
  message: "Alguien tocó el timbre."
```

Para controlar Windows, activá por separado el audio o el bloqueo. Ambos permisos empiezan apagados. Cualquier usuario o automatización que pueda enviar notificaciones a este equipo podrá ejercer los permisos concedidos. No incluyas datos confidenciales en avisos visibles en pantalla.

```yaml
action: notify.mobile_app_mi_pc
data:
  message: homedesk
  data:
    homedesk_command: volume_up
```

| homedesk_command | Efecto |
| --- | --- |
| volume_up | Un paso de volumen hacia arriba |
| volume_down | Un paso hacia abajo |
| mute_toggle | Alterna silencio y sonido |
| lock | Solicita el bloqueo de la sesión de Windows. No permite desbloquear. |
| play_pause, previous, next, stop | Teclas de transporte multimedia de Windows con permiso multimedia |
| monitor_off | Solicitar apagar la pantalla, con permiso de pantalla |
| camera | Ventana de 30 s para la única cámara local configurada, con apertura automática activada |
| sleep, restart, shutdown | Solicitar suspender, reiniciar o apagar. Requiere habilitar energía y confirmar en la PC en 30 s. |

No se fuerza el cierre de aplicaciones. Guardá tu trabajo antes de aprobar. Enviar órdenes sin permisos no las activa. Cada solicitud admite un solo comando.

Se ignoran repeticiones de audio en 350 ms y de bloqueo en 60 s. El mensaje debe ser exactamente `homedesk` y llevar el campo anidado del ejemplo. El canal solo admite alias locales autorizados para abrir programas, sin argumentos ni comandos de consola. El envío no acredita que Windows haya realizado la acción. Para detener la recepción, pulsá **Desconectar avisos y controles**. Se eliminan el token local y permisos de control, sin detener los sensores. Revocá también el token en el perfil del servidor si ya no se usará. La acción puede seguir visible mientras exista el registro Mobile App.

## Qué se comparte

| Entidad | Origen |
| --- | --- |
| CPU y RAM (%) | Uso total de Windows. La CPU aparece tras la segunda lectura. |
| Disco libre (GiB) | Volumen del sistema, espacio disponible para el usuario. |
| Tiempo encendido e inactividad (min) | Reloj de Windows y último evento de entrada de la sesión. No se capturan teclas. |
| Corriente externa | Se publica si Windows conoce el estado de alimentación. |
| Batería (%) y cargando | Solo con una batería detectable y porcentaje válido. |
| Ubicación | Opcional. Envía coordenadas y precisión al rastreador de Mobile App. |

El panel local toma muestras cada 5 segundos. La sincronización se realiza cada minuto mientras la aplicación está activa y hay conexión. No interpretes la última lectura como prueba de que el equipo sigue conectado. Windows puede conservar el tiempo encendido al usar inicio rápido.

Los sensores adicionales están desactivados de inicio. Se muestrean aproximadamente cada 30 s y se incluyen en el envío periódico. GPU usa el motor más ocupado según los contadores de rendimiento de Windows. Las temperaturas máximas de CPU y GPU requieren [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) activo con su proveedor WMI y hardware compatible. Cámara y micrófono son estimaciones a partir de los registros de uso de Windows para el usuario actual. No se captura imagen ni audio del PC. Controladores que no actualizan esos registros pueden dejar lecturas obsoletas. Una fuente ausente se omite. Desactivar un sensor detiene los envíos, no borra datos históricos ni actualiza la última lectura a cero.

La ubicación empieza apagada. Al habilitarla, Windows debe permitir ubicación para aplicaciones de escritorio. Se intenta enviar cada cinco minutos. La posición puede ser aproximada, especialmente en equipos sin GPS. Desactivar impide nuevas muestras, no elimina el historial del servidor.

## Verificación en una PC real

1. Compará batería, memoria y disco con Windows. Desenchufá el cargador y pulsá **Sincronizar ahora**. Verificá el cambio en Home Assistant.
2. Probá minimizar a bandeja y recuperar el panel. Desconectá la red y comprobá que vuelva a sincronizar en el próximo ciclo tras reconectar.
3. Activá ubicación solo si querés compartirla. Verificá el rastreador y volvé a apagarla. Un permiso denegado no debe afectar las demás entidades.
4. Como primera automatización, elegí la entidad Batería, disparador numérico por debajo de 20 %, condición Corriente externa apagada y una notificación al teléfono. Usá los identificadores creados en tu propia instancia.

## Privacidad y recuperación

El primer perfil se guarda en %LOCALAPPDATA%\HomeDesk\device.dat y los demás en device-2.dat a device-6.dat. Las credenciales se protegen mediante DPAPI del usuario actual. El navegador usa un perfil propio en la misma carpeta. No compartas esa carpeta. **Desvincular** detiene los envíos. Eliminá también el dispositivo desde Mobile App para invalidar el webhook. Para eliminar todo el almacenamiento local, cerrá HomeDesk y borrá %LOCALAPPDATA%\HomeDesk. Si el registro quedó huérfano, retiralo en Home Assistant antes de volver a vincular.

## Compilación

Solo en GitHub Actions, mediante Windows portable → Run workflow. Se publica para win-x64 con .NET 10. La prueba incluida usa sensores de Windows y un servidor simulado. No certifica la vinculación real, la ubicación física ni la autenticación del panel en tu red.
