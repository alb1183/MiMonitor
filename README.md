<div align="center">

<img src="MiMonitor/docs/img/icon.png" width="80" alt="Icono de MiMonitor">

# MiMonitor

**Monitor de hardware para Windows con widget de escritorio, en español y con tema oscuro.**
Temperaturas, cargas, relojes, potencia y ventiladores de tu PC, de un vistazo.

*A dark-themed Spanish hardware monitor and desktop widget for Windows, built on LibreHardwareMonitor.*

![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?logo=windows&logoColor=white)
![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![WPF](https://img.shields.io/badge/UI-WPF-7C6CF2)
![Idioma](https://img.shields.io/badge/idioma-espa%C3%B1ol-CDA869)
![Licencia](https://img.shields.io/badge/licencia-MPL--2.0-E8806F)

<br>

<img src="MiMonitor/docs/img/preview-main-1.png" width="820" alt="Ventana principal de MiMonitor con los sensores de la tarjeta gráfica">

</div>

---

## ✨ Qué tiene

- 🌡️ **Todos los sensores de tu PC**: CPU, tarjeta gráfica, memoria, discos, placa base, ventiladores, red y fuente de alimentación.
- 📈 **Tarjetas con gráfica**: cada sensor muestra su valor actual, el mínimo, el máximo y su historial reciente.
- 🖥️ **Widget de escritorio** que se queda en el fondo (o encima de todo), con dos estilos a elegir.
- ⭐ **Elige qué ver**: marca con la estrella los sensores que quieres en el widget y renómbralos a tu gusto.
- 🔥 **Avisos de un vistazo**: el valor se pone en coral cuando algo se calienta (≥ 80 °C) o va al límite (≥ 90 %).
- 🇪🇸 **Todo en español**, con unidades bien escritas (`45,2 °C`, `3,6 GHz`, `12,4 MB/s`).
- 🌙 **Tema oscuro de verdad**: sin ventanas ni menús blancos de Windows.
- 🚀 **Ligero**: vive en la bandeja del sistema y puede arrancar con Windows.

## 📸 Capturas

### Widget de escritorio

<table>
  <tr>
    <td align="center"><img src="MiMonitor/docs/img/preview-widget.png" width="330" alt="Widget en estilo compacto"></td>
    <td align="center"><img src="MiMonitor/docs/img/preview-widget-cards.png" width="330" alt="Widget en estilo tarjetas"></td>
  </tr>
  <tr>
    <td align="center"><b>Compacto</b><br><sub>Una fila por sensor y barra en las cargas</sub></td>
    <td align="center"><b>Tarjetas</b><br><sub>Número grande y pastillas de color</sub></td>
  </tr>
</table>

### Ventana principal y ajustes

<table>
  <tr>
    <td align="center" width="62%"><img src="MiMonitor/docs/img/preview-main-0.png" alt="Sensores del procesador"></td>
    <td align="center" width="38%"><img src="MiMonitor/docs/img/preview-settings.png" alt="Ventana de ajustes"></td>
  </tr>
  <tr>
    <td align="center"><sub>Procesador: cargas de cada núcleo con su historial</sub></td>
    <td align="center"><sub>Ajustes: intervalo, driver, hardware, widget e inicio con Windows</sub></td>
  </tr>
</table>

## 📥 Instalación

1. Instala el **[.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)** (x64) si no lo tienes.
2. Descarga `MiMonitor.exe` de la sección **Releases** de este repositorio (o compílalo, ver *Compilar* más abajo).
3. Ábrelo y acepta el aviso de administrador.

> [!NOTE]
> MiMonitor necesita **permisos de administrador**, igual que LibreHardwareMonitor: sin ellos Windows no deja leer
> los sensores de la CPU, la placa base ni los ventiladores.
> Si tienes instalado [PawnIO](https://pawnio.eu/), MiMonitor lo usa automáticamente como driver.

## 🖱️ Cómo se usa

| Quiero… | Cómo |
|---|---|
| Ver un componente | Clic en la barra lateral |
| Añadir o quitar un sensor del widget | ⭐ en la tarjeta, doble clic o clic derecho |
| Ponerlo en grande en el widget | Clic derecho → *Mostrar en grande en el widget* |
| Renombrar un sensor | Clic derecho en la tarjeta → *Renombrar…* |
| Mostrar u ocultar el widget | Botón *Widget* de arriba o menú de la bandeja |
| Mover el widget | Arrastrarlo |
| Fijarlo encima, cambiar de estilo, salir | Clic derecho en el widget (o **⋯** en el estilo tarjetas) |
| Poner a cero mínimos y máximos | Botón ⟳ de arriba |
| Intervalo, driver, opacidad, inicio con Windows | ⚙ Ajustes |

- Al cerrar la ventana, MiMonitor sigue en la bandeja (se puede cambiar en Ajustes). Para salir del todo: *Salir* en la bandeja o en el widget.
- La primera vez, el widget muestra temperatura y carga de la CPU y de la gráfica, la memoria y la temperatura del primer disco.

## 💾 Dónde guarda tus datos

| Archivo | Qué contiene |
|---|---|
| `%LOCALAPPDATA%\MiMonitor\config.json` | Sensores del widget, nombres personalizados, posiciones, intervalo y driver |
| `%LOCALAPPDATA%\MiMonitor\log.txt` | Registro breve (arranque y errores) |

*Iniciar con Windows* crea una tarea programada llamada **MiMonitor**: es la única forma de abrir una app de administrador
al arrancar sin que salte el aviso de UAC (el original hace lo mismo).

## 🛠️ Compilar

C# + WPF sobre **.NET 10** (`net10.0-windows`, x64). La librería `LibreHardwareMonitorLib` incluye `net11.0` entre sus
destinos, así que hace falta el **SDK de .NET 11** (basta con una copia local en `.dotnet\`, fuera de git):

```powershell
# SDK local (una sola vez)
.\dotnet-install.ps1 -Channel 11.0 -Quality preview -InstallDir .dotnet -NoPath

$env:DOTNET_ROOT = "$PWD\.dotnet"
.\.dotnet\dotnet.exe build MiMonitor -c Release -p:Platform=x64
.\.dotnet\dotnet.exe publish MiMonitor -c Release -p:Platform=x64 -r win-x64 --self-contained false `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o MiMonitor\publish
```

El ejecutable queda en `MiMonitor\publish\MiMonitor.exe`. Para regenerar el icono: `powershell -File MiMonitor\tools\make-icon.ps1`.

**Capturas sin abrir la app:** `MiMonitor.exe --preview <carpeta>` lee los sensores unos segundos y guarda PNG de la ventana,
el widget (en los dos estilos) y los ajustes, sin tocar tu `config.json`. Las de este README salen de
`--preview MiMonitor\docs\img`. Sin administrador también funciona (`dotnet MiMonitor.dll --preview …`), pero faltan sensores.

<details>
<summary><b>Estructura del código</b></summary>

<br>

| Archivo | Contenido |
|---|---|
| `Monitor.cs` | `Monitor` (abre `Computer`, lee en un hilo aparte y copia los valores en el hilo de la interfaz), `SensorView`, `HardwareView` |
| `Format.cs` | Nombres en español, iconos, colores por tipo de sensor y formato de valores |
| `MainWindow.xaml(.cs)` | Ventana principal: barra lateral y tarjetas |
| `WidgetWindow.cs` | `WidgetController` (qué sensores, visibilidad) y la tarjeta de escritorio |
| `Sparkline.cs` | Gráfica de historial (90 lecturas) |
| `SettingsWindow.cs` | Ajustes y `Autostart` (tarea programada) |
| `Dialogs.cs` | `Ui` (ventanas oscuras, avisos) y `PromptWindow` |
| `Tray.cs` | Icono de bandeja con menú WPF oscuro |
| `Preview.cs` | `--preview` (capturas) |
| `App.xaml` | Paleta, estilos, interruptores y barra de desplazamiento |

</details>

<details>
<summary><b>Notas técnicas</b></summary>

<br>

- **Driver:** `HardwareDriver.Kind` se fija antes de `Computer.Open()`. *Automático* usa PawnIO si está instalado y HAWK si no
  (el original usa HAWK). Cambiarlo exige reiniciar la app.
- La librería no dice si el driver se abrió: el aviso de la barra superior se basa en si el proceso está elevado y si PawnIO está instalado.
- **Red:** solo se muestran los adaptadores físicos (`MSFT_NetAdapter.HardwareInterface`, como `Get-NetAdapter`);
  `Win32_NetworkAdapter.PhysicalAdapter` no vale porque da por físicos VMware y TAP. Ajustes → *Mostrar adaptadores de red virtuales*.
  Los identificadores de la librería llevan cada parte escapada (`/nic/%7B…%7D`).
- `config.json` admite `NaN` (posiciones aún sin colocar) con `JsonNumberHandling.AllowNamedFloatingPointLiterals`.
- Los sensores de datos y transferencia vienen en **bytes** (B, B/s); *Connection Speed* en bits/s.
- El widget es una ventana WPF con `AllowsTransparency` y `WS_EX_TOOLWINDOW` (sin botón ni Alt+Tab); si no está fijado
  encima, tiene `Progman` como propietario para seguir visible tras Win+D.
- No pongas un estilo implícito de `TextBlock` en `App.xaml`: rompe menús y desplegables.
- Los iconos son glifos de *Segoe Fluent Icons*.

</details>

<details>
<summary><b>Traer cambios del LibreHardwareMonitor original</b></summary>

<br>

```powershell
git fetch upstream
git merge upstream/master
```

Todo el código propio está en `MiMonitor\` y la librería no se modifica, así que no debería haber conflictos;
si cambia la API de la librería, hay que ajustar `Monitor.cs`.

</details>

## 🙏 Créditos y licencia

MiMonitor es una interfaz nueva sobre **[LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor)**,
que hace todo el trabajo de leer los sensores. Se usa su librería `LibreHardwareMonitorLib` sin modificarla; el código propio está en [`MiMonitor/`](MiMonitor).
El README del proyecto original está en [`README.upstream.md`](README.upstream.md).

Distribuido bajo la licencia **[MPL-2.0](LICENSE)**, la misma que el proyecto original.
