# Avisos y licencias de terceros

Blewsky se publica bajo licencia MIT (ver `LICENSE`). Usa los componentes de abajo, cada uno con su propia licencia.
Esta lista se armó a mano a partir de `ImplantPlan.csproj`: **antes de cada publicación conviene verificarla** (ver al final).

| Componente | Uso | Licencia | Sitio |
|---|---|---|---|
| fo-dicom 5 | Lectura de archivos DICOM | Microsoft Public License (MS-PL) | https://github.com/fo-dicom/fo-dicom |
| fo-dicom.Codecs 5 | Códecs nativos para series DICOM comprimidas (JPEG, JPEG-LS, JPEG 2000, RLE) | Declarada en el paquete NuGet (verificar la de la versión usada). Incluye códecs nativos de terceros (por ejemplo libjpeg, CharLS, OpenJPEG) con licencias tipo BSD | https://www.nuget.org/packages/fo-dicom.Codecs |
| HelixToolkit.Wpf 2.x | Visor 3D | MIT | https://github.com/helix-toolkit/helix-toolkit |
| PDFsharp-wpf 6.1.1 | Informes PDF | MIT | https://github.com/empira/PDFsharp |
| .NET 8 (runtime incluido en la versión self-contained) | Ejecución | MIT (.NET Foundation / Microsoft) | https://github.com/dotnet/runtime |
| Dependencias indirectas de los paquetes anteriores (por ejemplo Microsoft.Extensions.*) | — | En general MIT; la lista exacta sale del comando de abajo | — |
| Inno Setup 6 (solo para armar el instalador; el instalador incluye su cargador) | Instalador | Licencia de Inno Setup (uso libre) | https://jrsoftware.org/isinfo.php |

## Qué exige cada licencia
- **MIT:** conservar el aviso de copyright y el texto de la licencia en las copias del software. Este archivo y `LICENSE` viajan dentro del programa (carpeta de instalación, menú Ayuda → Licencia y avisos de terceros).
- **MS-PL:** se puede usar, modificar y redistribuir; si se redistribuye el código fuente de fo-dicom, la licencia va con él; si solo se distribuye binario, la licencia no puede ofrecer menos derechos que MS-PL sobre ese componente. Mantener los avisos de copyright y patente que traiga el paquete.

## Cómo verificar y actualizar esta lista
En una carpeta con el proyecto y .NET 8 instalado:

```
dotnet list ImplantPlan.csproj package --include-transitive
```

Para cada paquete, abrir su página en nuget.org y confirmar la licencia (campo "License"). Si se agrega un paquete, agregarlo acá en el mismo cambio.

## Lo que NO incluye Blewsky
- Ningún archivo, modelo 3D, catálogo oficial ni imagen de fabricantes de implantes, de manguitos o de otros programas.
- Los catálogos de `Libraries/` son genéricos y propios. Las medidas del catálogo interno son orientativas y deben confirmarse con el fabricante (ver `docs/NOMBRE-Y-MARCAS.md`).
- Las marcas mencionadas en el programa pertenecen a sus dueños y se nombran solo para identificar compatibilidad.

## FFmpeg
El instalador incluye ffmpeg.exe (https://ffmpeg.org), bajo licencia GPL. Código fuente en https://ffmpeg.org/download.html.
