# Bibliotecas de Blewsky

Las bibliotecas son archivos JSON (catálogo) más, opcionalmente, archivos STL (forma 3D). **Blewsky no incluye archivos, medidas oficiales ni modelos de ningún fabricante**: los de esta carpeta son genéricos y propios. Cada usuario carga los suyos, con los datos de su catálogo vigente.

## Dónde las lee el programa hoy
Carpeta de datos del usuario (Ayuda → *Abrir carpeta de datos del usuario*):
- instalado: `%AppData%\ImplantPlan\`
- portable (existe `portable.flag` junto al `.exe`): carpeta `datos\` junto al `.exe`

| Archivo | Qué es |
|---|---|
| `implantes.json` | Catálogo de implantes (lista de modelos) |
| `manguitos.json` | Biblioteca de manguitos (casquillos guía) |
| `modelos\*.stl` | Formas 3D de implantes (opcional) |

Si el archivo no existe, el programa lo crea con su catálogo interno. Si el JSON tiene un error, avisa y usa los genéricos (el archivo no se pisa). **Las unidades son milímetros.**

### Usar los catálogos genéricos de esta carpeta
1. Cerrá Blewsky.
2. Copiá `implantes\implantes-genericos.json` a la carpeta de datos como `implantes.json` (o pegá sus bloques dentro del tuyo), y `manguitos\manguitos-genericos.json` como `manguitos.json`.
3. Abrí Blewsky. En *Agregar implante* aparecen los modelos nuevos.

## Formato de `implantes.json`
Lista de objetos. Los nombres de los campos van exactamente así (distingue mayúsculas):

```json
[
  {
    "Brand": "Genérico",
    "Name": "Cónico estándar",
    "Diameters": [3.5, 4.0, 4.5, 5.0],
    "Lengths": [8, 10, 11.5, 13, 15],
    "Tapered": true,
    "ApexRatio": 0.75,
    "SleeveDia": 0,
    "MeshFile": "",
    "Note": "De dónde salen las medidas"
  }
]
```
- `Diameters` / `Lengths`: diámetros y longitudes disponibles (mm). Obligatorias.
- `Tapered`: `true` si el cuerpo es cónico; `ApexRatio` = diámetro del ápice / diámetro de la plataforma (entre 0,2 y 1).
- `SleeveDia`: diámetro interno del manguito en la guía (0 = automático: diámetro + 0,6).
- `MeshFile`: STL propio del implante (opcional). Nombre de un archivo dentro de `modelos\` o ruta completa. El programa detecta el eje y lo escala al diámetro y longitud elegidos. Solo afecta la vista 3D. Si no se encuentra, dibuja un cilindro o cono.
- `Note`: origen de las medidas. Recomendado: anotá de qué catálogo y año las sacaste.

## Formato de `manguitos.json`
```json
[
  { "Name": "Mi manguito Ø int. 5,0", "Inner": 5.0, "Outer": 7.0, "Height": 5 }
]
```
`Inner` = diámetro interno, `Outer` = diámetro externo (0 = interno + 2,6), `Height` = altura sobre la superficie de la guía (0 = 6 mm). Con todo en 0 es la entrada "Automático".

## Formatos previstos (todavía no los lee el programa)
Se documentan ahora para que las bibliotecas que armes hoy sirvan cuando se sumen los módulos. Pueden cambiar antes de implementarse.

**Brackets (módulo IBT)** — `brackets\catalogo.json`:
```json
[
  { "Name": "Mi bracket 0.022", "Slot": 0.022, "MeshFile": "brackets/mi-bracket.stl",
    "Prescription": { "Torque": -7, "Angulation": 5, "Rotation": 0 }, "BaseThickness": 0.3, "Note": "" }
]
```
**Dientes (prótesis, coronas, ortodoncia)** — `dientes\catalogo.json`:
```json
[
  { "Name": "Incisivo central superior", "Fdi": 11, "MeshFile": "dientes/11.stl", "WidthMm": 8.6, "HeightMm": 10.5 }
]
```
Los STL se esperan en milímetros, con el eje del diente alineado a Z y la cara oclusal/incisal hacia +Z.

## Reglas para las bibliotecas que se compartan
- Subí solo datos y archivos propios, o de los que tengas autorización escrita para redistribuir. **No subas STL, catálogos escaneados ni imágenes de fabricantes sin permiso.**
- Medidas tomadas de un catálogo público: anotá la fuente en `Note` y recordá que son orientativas.
