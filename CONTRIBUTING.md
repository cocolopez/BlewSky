# Cómo contribuir a Blewsky

¡Gracias por querer ayudar! Blewsky es software libre (MIT) para planificación 3D de implantes. Como toca la salud de personas, pedimos cuidado extra.

## Antes de empezar
- Abrí un *issue* contando qué querés cambiar, sobre todo si es grande o toca cálculos (distancias, guía, alineación).
- Leé `docs/VALIDACION.md` y `docs/CORE.md`.

## Compilar y probar
Necesitás Windows y el SDK de .NET 8: `dotnet build ImplantPlan.csproj -c Release`. El workflow de GitHub Actions también compila cada *push*.
Probá a mano lo que cambies (hay pruebas sugeridas en `docs/INTERFAZ.md`) y, si tocás cálculos, anotá cómo lo verificaste.

## Reglas del código
- Todo en español (textos del programa, comentarios, documentación).
- Código nuevo en archivos nuevos cuando se pueda (clases parciales `MainWindow.*.cs`; lógica sin interfaz en `Core/`).
- No renombres ni borres los `x:Name` de `MainWindow.xaml`; cada `Click=` del XAML necesita su método.
- No cambies el comportamiento de lo que ya funciona sin hablarlo antes.
- Las unidades son milímetros; el volumen está orientado en LPS (x izquierda del paciente, y posterior, z arriba).
- Sin dependencias nuevas sin discutirlo; si se suma una, agregá su licencia a `THIRD-PARTY-NOTICES.md` en el mismo cambio.

## Qué NO se acepta
- Archivos, modelos 3D, catálogos escaneados, imágenes o textos de fabricantes u otros programas sin permiso escrito para redistribuirlos.
- Logos, íconos o textos copiados de otros programas.
- Cambios que quiten o escondan el aviso médico ("No es un dispositivo médico certificado. Uso bajo responsabilidad del profesional.").
- Código tomado de otro proyecto con licencia incompatible con MIT. Podés inspirarte en una funcionalidad, pero escribila vos.

## Licencia de lo que aportes
Al enviar un cambio aceptás que se publique bajo la licencia MIT del proyecto.

## Pull requests
Una idea por PR, descripción de qué cambia y cómo lo probaste, y capturas si toca la interfaz.
