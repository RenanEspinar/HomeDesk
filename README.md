# HomeDesk · Windows

Panel de Home Assistant y sensores para una PC o portátil. Versión preliminar independiente para Windows 10 2004 o posterior y Windows 11, x64. Sin relación oficial con Home Assistant. No requiere HomeCar, MQTT ni una instalación local de .NET.

## Probar la versión privada

1. Abrí [Actions → Windows portable](https://github.com/RenanEspinar/HomeDesk/actions/workflows/windows.yml) con tu sesión de GitHub. Elegí la última ejecución exitosa y descargá **HomeDesk-0.2.0-preview-win-x64** en Artifacts. El archivo se conserva hasta 60 días.
2. Extraé la carpeta completa. La versión preliminar no tiene firma de editor. Compará el resultado de `Get-FileHash .\HomeDesk.exe -Algorithm SHA256` con el SHA-256 del resumen de la ejecución en Actions y HomeDesk.exe.sha256 para detectar errores de copia. El hash del mismo paquete no sustituye una firma. No desactives protecciones de Windows.
3. Abrí **HomeDesk.exe** como usuario normal. Para el panel necesitás [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/). El modo local permite revisar las métricas sin vincular nada.
4. Escribí la URL base sin /lovelace ni rutas. Preferí HTTPS con certificado válido. HTTP solo se habilita manualmente para IPv4 privada o loopback y transmite datos y credenciales en claro. No uses HTTP en redes compartidas o remotas.
5. **Abrir panel** inicia la sesión web normal de Home Assistant. Solo permite navegación en el mismo origen. No admite proveedores de inicio de sesión externos, ventanas emergentes, descargas ni permisos web. La sesión web es independiente de los sensores.

## Agregar el dispositivo

En el servidor debe estar activa la integración [Mobile App](https://www.home-assistant.io/integrations/mobile_app/), incluida con default_config. Si la desactivaste, agregá `mobile_app:` a configuration.yaml y reiniciá Home Assistant.

- En Home Assistant → Perfil → Seguridad, creá un **token de acceso de larga duración** exclusivo para este registro. Usá una cuenta sin privilegios de administrador cuando sea posible. Nunca pegues ese token en el repositorio, tickets ni capturas.
- Elegí un nombre único para el equipo, pegá el token en HomeDesk y presioná **Vincular y compartir sensores**. El registro de sensores no guarda el token. Podés revocarlo si solo usás sensores. Si activás el canal de avisos, su token debe permanecer vigente.
- En Ajustes → Dispositivos y servicios → Mobile App, buscá el equipo por su nombre. Esperá hasta dos ciclos si el servidor todavía está preparando el registro. Los identificadores de las entidades dependen del nombre y de tu instancia.
- **A bandeja** mantiene la aplicación activa. Doble clic en el icono para volver. Cerrar la ventana finaliza los envíos. No hay servicio oculto ni inicio automático.

## Avisos emergentes y controles · 0.2

1. Si ya usás 0.1, cerrá la aplicación anterior antes de abrir la nueva. Se conserva el registro de tu PC. En **Mi PC → Avisos y control**, pulsá **Probar aviso** para ver una prueba local, sin consultar el servidor.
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

Se ignoran repeticiones de audio en 350 ms y de bloqueo en 60 s. El mensaje debe ser exactamente `homedesk` y llevar el campo anidado del ejemplo. No se admiten comandos de consola ni ejecución de archivos. El envío no acredita que Windows haya realizado la acción. Para detener la recepción, pulsá **Desconectar avisos y controles**. Se eliminan el token local y permisos de control, sin detener los sensores. Revocá también el token en el perfil del servidor si ya no se usará. La acción puede seguir visible mientras exista el registro Mobile App.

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

La ubicación empieza apagada. Al habilitarla, Windows debe permitir ubicación para aplicaciones de escritorio. Se intenta enviar cada cinco minutos. La posición puede ser aproximada, especialmente en equipos sin GPS. Desactivar impide nuevas muestras, no elimina el historial del servidor.

## Verificación en una PC real

1. Compará batería, memoria y disco con Windows. Desenchufá el cargador y pulsá **Sincronizar ahora**. Verificá el cambio en Home Assistant.
2. Probá minimizar a bandeja y recuperar el panel. Desconectá la red y comprobá que vuelva a sincronizar en el próximo ciclo tras reconectar.
3. Activá ubicación solo si querés compartirla. Verificá el rastreador y volvé a apagarla. Un permiso denegado no debe afectar las demás entidades.
4. Como primera automatización, elegí la entidad Batería, disparador numérico por debajo de 20 %, condición Corriente externa apagada y una notificación al teléfono. Usá los identificadores creados en tu propia instancia.

## Privacidad y recuperación

La credencial webhook se guarda mediante DPAPI del usuario actual en %LOCALAPPDATA%\HomeDesk\device.dat. El navegador usa un perfil propio en la misma carpeta. No compartas esa carpeta. **Desvincular** detiene los envíos. Eliminá también el dispositivo desde Mobile App para invalidar el webhook. Para eliminar todo el almacenamiento local, cerrá HomeDesk y borrá %LOCALAPPDATA%\HomeDesk. Si el registro quedó huérfano, retiralo en Home Assistant antes de volver a vincular.

## Compilación

Solo en GitHub Actions, mediante Windows portable → Run workflow. Se publica para win-x64 con .NET 10. La prueba incluida usa sensores de Windows y un servidor simulado. No certifica la vinculación real, la ubicación física ni la autenticación del panel en tu red.
