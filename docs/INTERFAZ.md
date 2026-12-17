# Interfaz: aspecto estilo Apple

Cambios estéticos traídos de la versión *bs-apple* a bs (no se tocó nada de lo funcional: módulos, .bsproj, registro de errores, Core/).

## Archivos
- `Theme.xaml`: tema completo de bs-apple (radios de 7-12 px, `Card`, `Hairline`, `Glass`, sombras `PopShadow`/`ThumbShadow`, `AccentBtn`, `TrafficBtn`, sliders iOS, menús de vidrio, pestañas de píldora, barra de estado oscura). Se agregó `ModuleTab` (pestañas de módulo) adaptado a la píldora.
- `MainWindow.xaml`: `WindowChrome` + borde `WinFrame`; fila 1 = `TitleBar` (42 px) con botones de colores, ícono, nombre, menús y selector Avanzado/Básico. Se conservaron los menús y elementos de bs (.bsproj, módulos, registro de errores, badge de errores). "Hacer este paso" usa `AccentBtn`. La fila de módulos quedó con margen y color acordes.
- `MainWindow.Chrome.cs` (nuevo): cerrar / minimizar / maximizar, compensación del marco al maximizar y en pantalla completa.
- `DwmHelper.cs` (nuevo) + `App.xaml.cs`: barra de título nativa con los colores del programa en todos los diálogos.
- `MainWindow.Layout.cs`: `FullScreen_Click` llama a `ApplyChromeState()`.
- Diálogos (`AddImplant`, `Welcome`, `RequestModels`, `ImportModel`, `ImpressionCt`): fuente *Segoe UI Variable Text*.
- `MainWindow.Core.cs`: la insignia "PRÓXIMAMENTE" usa esquinas redondeadas.
- `installer/`: `Blewsky.iss` (URLs, textos, color de títulos), `aviso.rtf`, `wizard.bmp`, `wizard@2x.bmp`.

## Pruebas manuales sugeridas
1. Los tres botones de la barra de título: cerrar, minimizar y maximizar/restaurar; arrastrar la barra; doble clic para maximizar.
2. Maximizada no debe pasarse del monitor; F11/Pantalla completa oculta la barra y el borde.
3. Menús (Archivo, Paneles, Módulo, Ayuda) y selector Avanzado/Básico responden con clic.
4. Cambiar de módulo: pestaña activa con fondo azul; módulo no disponible muestra "PRÓXIMAMENTE".
5. Abrir diálogos: barra de título oscura (Windows 10/11).
6. Compilar el instalador con Inno Setup.
