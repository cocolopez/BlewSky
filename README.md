# Blewsky (bs.zip)

Programa para Windows (C# / WPF, .NET 8) de planificación de implantes dentales, inspirado en Blue Sky Plan.

## Compilar (GitHub Actions)
1. Descomprimí `bs.zip` en un repositorio nuevo y hacé push a `main`.
2. En la pestaña **Actions** corre "Build ImplantPlan (Windows)".
3. Bajá el artefacto `ImplantPlan-win-x64` y ejecutá `ImplantPlan.exe` (no necesita instalar .NET).

## Qué incluye (v0.1)
- Carga de carpetas DICOM (CBCT/TC, sin comprimir o comprimido JPEG/JPEG2000/RLE), con reorientación automática al sistema del paciente (cortes axiales, coronales, sagitales, oblicuos o con gantry inclinado) y caso de demostración.
- Cortes axial, coronal y sagital, con ventana/nivel, zoom y desplazamiento.
- Marcado del arco dentario → panorámica y cortes transversales.
- Colocación de implantes (modelo del catálogo, diámetro, longitud, inclinación en dos planos, mover con mouse/teclado).
- Catálogo de implantes editable (`%AppData%\ImplantPlan\implantes.json`): marca, modelo, diámetros, longitudes, forma cilíndrica/cónica y diámetro del manguito.
- Trazado del conducto dentario inferior, con control de distancia de seguridad (nervio e implantes entre sí).
- Vista 3D del hueso (umbral ajustable), implantes y nervio.
- Guía quirúrgica con manguitos y perforaciones coaxiales → exportación STL.
- Escaneo intraoral: importar STL, alinearlo con el CBCT (puntos en común + refinamiento ICP) y diseñar la guía sobre él, con holgura de ajuste configurable.
- Alineación del escaneo: el ICP ignora zonas metálicas del CBCT (umbral en HU), contorno del escaneo sobre los cortes, mapa de error en 3D (verde = calza, rojo = lejos) y ajuste fino con botones (mover/girar por eje).
- Guía: biblioteca de manguitos editable (`%AppData%\ImplantPlan\manguitos.json`), ventanas de inspección (clic en la guía 3D), texto grabado y análisis de retención (socavado en rojo sobre el escaneo, con búsqueda de la mejor dirección de inserción).
- Trazado: panorámica con espesor ajustable (1–30 mm) y modo promedio o MIP; los puntos del nervio se ordenan a lo largo del arco y, al clicar en la panorámica, conservan el desplazamiento vestíbulo-lingual del trazado; deshacer/rehacer general (Ctrl+Z / Ctrl+Y, menú Edición) para implantes, nervio, arco y ventanas.
- Informe PDF (Archivo → Exportar informe): datos del caso, tabla de implantes con distancias al nervio y entre implantes (en rojo los que hay que revisar), captura de las vistas y dos cortes por el eje de cada implante con el nervio y la zona de seguridad.
- Pestaña "Volumen 3D": render de volumen por trazado de rayos (hueso sombreado, piel + hueso, MIP), con rotación con el mouse, zoom y umbral ajustable.
- Nervio semiautomático: con 2 o más puntos marcados, busca el conducto en cada corte transversal (zona menos densa rodeada de hueso más denso) y elige el recorrido más continuo; avisa de los cortes donde el conducto casi no se ve. Es una ayuda, no reemplaza la revisión.
- Diente virtual: corona paramétrica (mesiodistal, vestíbulo-lingual, altura) sobre cada implante, visible en 3D y exportable a STL, para planificar con la prótesis en mente. No incluye escaneo de la encía ni diseño de pilar a medida.
- Escaneos: además de STL se importan PLY (ASCII o binario little-endian) y OBJ, en milímetros.
- Guía sobre escaneo: opción "Bloquear socavados" (según la dirección de inserción elegida o la mejor calculada) para que la guía pueda retirarse sin trabarse.
- Informe PDF: datos del paciente y del profesional (Archivo → Datos del paciente...), logo opcional, parámetros de la guía, retención, observaciones y línea de firma en la última página.
- Regla, guardado/apertura de planes (.iplan), exportación del hueso en STL y captura PNG.

## Forma 3D real de un implante (opcional)
Copiá el STL del fabricante a `%AppData%\ImplantPlan\modelos\` y en `implantes.json` poné `"MeshFile": "nombre.stl"` en ese modelo (o una ruta completa). El programa detecta solo el eje y la plataforma y lo escala al diámetro y longitud elegidos; si no encuentra el archivo, dibuja el cilindro o cono de siempre. Solo afecta la vista 3D.

## Limitaciones conocidas
- El catálogo trae ~25 sistemas de marcas conocidas (Straumann, Nobel Biocare, Neodent, Osstem, Megagen, Zimmer Biomet, Dentsply, MIS, etc.) con diámetros y longitudes orientativos, más modelos genéricos y una plantilla. Son medidas aproximadas: confirmalas con el catálogo vigente de cada fabricante y editá `implantes.json` si difieren.
- La guía es una aproximación por voxels (0,25–0,4 mm). Con escaneo alineado copia dientes y mucosa; sin escaneo se apoya en la superficie del CBCT (menos precisa). El análisis de retención es geométrico (no reemplaza la prueba en boca ni en modelo).
- La alineación del escaneo depende de los puntos que marques; verificala siempre con el mapa de error y el contorno en los cortes. El plan (.iplan) guarda la ruta del STL y su transformación: si el archivo se movió, hay que reimportarlo.
- **Software en desarrollo, no validado clínicamente ni certificado como producto médico.**


## Instalador y versión portable
Al compilar en GitHub Actions se generan dos artefactos:
- **Blewsky-instalador**: `Blewsky-Setup-<versión>.exe` (Inno Setup, en español). Instala por usuario o para todos (pregunta al iniciar), con acceso directo opcional en el escritorio y desinstalador. Los datos del usuario (`%AppData%\ImplantPlan`: catálogo, manguitos, modelos STL) no se borran al desinstalar.
- **Blewsky-portable**: `Blewsky-portable-<versión>.zip`. Se descomprime y se ejecuta `Blewsky.exe`, sin instalar. Mientras exista `portable.flag` junto al ejecutable, los datos se guardan en la carpeta `datos` de esa misma carpeta.
El instalador no está firmado digitalmente: Windows SmartScreen puede mostrar una advertencia la primera vez.

## Interfaz (estilo Blue Sky Plan)
Tema oscuro (`Theme.xaml`), barra de iconos con herramientas, vistas MPR apiladas a la izquierda, vista grande (3D / Panorámica / Transversal / Volumen 3D) y panel derecho con **Asistente** (consejo, pasos y progreso que se calculan según lo que ya cargaste) y **Opciones**.

### Asistente y diálogos (estilo Blue Sky)
- **Bienvenida** al abrir (tipo de importación y tipo de caso; se puede desactivar). Menú Herramientas > Asistente de bienvenida.
- **Agregar implante**: marca, tipo, tabla de medidas (Etiqueta / Ø apical / Ø oclusal / Longitud), vista previa 3D, manguito (tubo guía) y arcada.
- Barra de pasos Anterior / Siguiente / Hacer este paso; los pasos cambian según el tipo de caso.
- Barras verticales de Corte (altura axial) y Densidad (umbral del volumen 3D); cubo de orientación en el 3D.

### Fase 2: flujo de la guía
- **Agujero mentoniano (semiautomático):** herramienta Mentoniano; se hace clic cerca y el punto se ajusta a la cavidad mejor rodeada de hueso (umbral = "Umbral hueso" de Opciones). Es una ayuda: verificarlo siempre. Se puede usar como primer punto del nervio.
- **Curva de la guía:** se dibuja el contorno en la vista axial (clic en el primer punto para cerrar; arrastrar puntos; clic en un lado para sumar uno; "Automática" la arma alrededor de los implantes). Al generar la guía se recorta a ese contorno (los implantes tienen que quedar dentro).
- **TC del modelo con marcadores:** se carga la TC del modelo/prótesis, se buscan los marcadores muy densos en las dos tomografías, se emparejan por distancias y se alinea (Horn). La superficie de la TC del modelo pasa a ser el "escaneo" de la guía.
- **Guardar caso:** plan, guía STL, dientes virtuales STL, informe PDF y pedido de piezas (texto) en una subcarpeta con el nombre del paciente. El plan guarda también mentonianos y curva.
