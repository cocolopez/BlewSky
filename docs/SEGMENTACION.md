# Segmentación de dientes del escaneo (etapa 4)

Se abre desde **Herramientas → Segmentar dientes del escaneo...** (usa el escaneo cargado en el proyecto, o abrí un STL desde la propia ventana). Separa las coronas de la encía y entre sí, mide cada diente, sugiere la numeración FDI y exporta cada diente como STL. Es la base para los módulos de ortodoncia e IBT. **No usa inteligencia artificial**: es geometría (curvatura) más tus semillas y correcciones.

## Cómo se usa
1. **Orientación:** hacia dónde mira la cara de masticación, qué arcada es y hacia dónde están los incisivos.
2. **Semillas:** *Sugerir semillas automáticamente* propone una semilla por diente buscando picos de altura (cúspides y bordes incisales) y uniendo los picos de un mismo diente (surcos poco profundos); es una SUGERENCIA que podés revisar, quitar o completar. O bien *Marcar un diente* y un clic sobre la corona de cada diente. La encía se detecta sola (borde del escaneo y parte baja); si no alcanza, marcá puntos de encía. Después **Segmentar** (con la opción de limpiar islas sueltas y bordes dentados, activada por defecto).
3. **Corrección manual:**
   - *Pincel* para agregar a un diente (solo toma lo que era encía) o pasar a encía; clic y arrastre, con radio ajustable.
   - *Dividir un diente:* un clic en cada parte.
   - *Fusionar* dos segmentos.
   - *Margen gingival:* una curva CERRADA alrededor del cuello del diente elegido; se pega al surco y el diente es todo lo que queda arriba de ella. Si la curva no rodea el diente, se rechaza con un mensaje.
   - Todo se puede deshacer y rehacer.
4. **Medidas y numeración:** por cada diente, ancho mesiodistal, ancho vestibulolingual y altura de la corona, con el eje longitudinal. *Numerar automático* ordena los dientes por la arcada (de la derecha a la izquierda del paciente), detecta ausencias por los huecos entre dientes (deja ese número sin usar) y sugiere el FDI; *Línea media...* permite indicar cuántos dientes hay del lado derecho; *Asignar FDI* lo corrige a mano. El ancho mesiodistal se mide en la franja de la corona donde están los puntos de contacto.
5. **Hueso de referencia:** si el escaneo está alineado con el CBCT, se muestra el hueso translúcido junto con los dientes.
6. **Exportar dientes (STL):** un archivo por diente (`diente-16.stl`, …) más `encia.stl`. Con *Cerrar la base* cada diente sale hermético con una base plana (sirve para moverlo como sólido). Las coordenadas son las del escaneo original.
7. **Guardar en el proyecto:** la segmentación (etiquetas por triángulo, comprimidas) y la numeración se guardan en el `.bsproj` y se restauran al abrirlo.

## Cómo funciona
Se calcula la curvatura media de la superficie (positiva en lo convexo, negativa en los surcos). Cada semilla se expande por la superficie con un costo mayor al cruzar concavidades, y cada punto queda con la semilla "más barata": los bordes caen en el margen gingival y en los espacios entre dientes. Código en `Core/ToothSegmentation.cs`; ventana en `SegmentationWindow.cs`.
Pruebas automáticas con arcadas sintéticas (coronas con cuello sobre una encía, ~62 mil vértices; incluye un molar de dos cúspides): más del 97 % de la corona con la etiqueta correcta, el límite entre dientes vecinos en el surco, pincel, dividir, fusionar y margen dibujado, semillas automáticas que encuentran los 3 dientes (con las dos cúspides del molar unidas), limpieza de ruido e islas, numeración con una ausencia detectada, medidas dentro de ±1,3 mm de lo esperado y guardado sin pérdidas. Con escaneos reales todavía no se probó.

## Límites que conviene conocer
- **Escaneos reales son más difíciles que el sintético:** apiñamiento, contactos muy cerrados, desgaste, restauraciones, brackets o saliva pueden dar bordes que no siguen el surco. Subí el peso de las concavidades, agregá semillas o corregí con el pincel y el margen; no esperes un resultado perfecto sin revisar.
- **Las semillas automáticas y la numeración FDI son sugerencias:** en incisivos con bordes parejos las semillas pueden juntar dos dientes (bajá "Fusión de cúspides"), en molares pueden partir uno (subila); la numeración detecta ausencias por huecos grandes y parte la arcada por la mitad salvo que indiques la línea media.
- **Las medidas** salen de la porción segmentada de la corona: dependen del margen que definas y no reemplazan una medición clínica.
- Las coronas segmentadas no incluyen la raíz; la base plana de la exportación es solo un cierre para poder manejar el diente como sólido.
- Mallas muy grandes (cientos de miles de vértices) tardan unos segundos en preparar la curvatura y en cada recoloreo.

## Pruebas sugeridas en Windows
La parte de cálculo se probó con pruebas automáticas, pero esta ventana no se pudo compilar donde se escribió. Antes de usarla:
1. Abrir un escaneo, marcar un punto en cada diente y segmentar.
2. Corregir un borde con el pincel y deshacer.
3. Dividir un diente y fusionarlo de nuevo.
4. Dibujar el margen de un diente y aplicarlo.
5. Numerar automático, exportar los STL, guardar el `.bsproj`, cerrar y reabrir: la segmentación debe volver.
