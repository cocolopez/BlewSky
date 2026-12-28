# Módulo Ortodoncia (etapa 5: análisis, setup, etapas y salida)

Se abre desde **Módulo → Ortodoncia** (botón *Abrir el análisis ortodóncico...*) o **Herramientas → Ortodoncia: análisis de las dos arcadas...**. Incluye el análisis (5a) y, desde el botón **Setup, etapas y salida...**, el setup (5b), las etapas (5c) y la salida (5d). Todo lo que calcula es orientativo: no reemplaza la medición clínica ni el criterio del profesional.

## Flujo
1. **Abrir arcada superior** y **arcada inferior** (STL, PLY u OBJ). Tienen que estar en el **mismo sistema de coordenadas y en oclusión** (como salen de un escaneo con registro de mordida); el programa no alinea las arcadas entre sí.
2. **Segmentar y numerar** cada una (ver `docs/SEGMENTACION.md`): elegí la cara oclusal, qué arcada es y hacia dónde están los incisivos, y numerá los dientes con FDI.
3. **Calcular el análisis.** Aparece el informe y los centros de los dientes se marcan en el 3D (azul superior, naranja inferior).
4. **Exportar** el informe (TXT) o la tabla de dientes (CSV). El caso (mallas, segmentaciones y numeración) se guarda dentro del `.bsproj`.

## Qué calcula
- **Por diente:** ancho mesiodistal (en la franja de la corona donde están los puntos de contacto), vestibulolingual y altura de corona.
- **Bolton:** anterior (13–23 contra 33–43; referencia 77,2 ± 1,65 %) y total (16–26 contra 36–46; 91,3 ± 1,91 %), con el exceso de material dentario en mm cuando se sale de lo esperado.
- **Análisis de espacio** (cada arcada): se ajusta una forma de arcada simétrica (curva de cuarto grado) a los centros de los dientes. *Espacio disponible* = largo de esa curva entre las caras mesiales de los primeros molares; *requerido* = suma de los anchos mesiodistales de los 10 dientes de adelante (15–11 y 21–25 / 45–41 y 31–35). La diferencia se clasifica: espacios (≥ +2 mm), sin discrepancia significativa (> −1), apiñamiento leve (−1 a −4), moderado (−4 a −7) o severo (< −7).
- **Resalte (overjet) y sobremordida (overbite)** entre las puntas de los incisivos centrales (11/21 contra 31/41).
- **Líneas medias:** superior e inferior respecto del eje de simetría de su propia arcada y diferencia entre ambas (+ = hacia la derecha del paciente).
- **Anchos intercanino** (entre puntas de caninos) **e intermolar** (entre centros de las coronas de los primeros molares).
- **Chequeos:** avisa si las caras oclusales de las dos arcadas no se miran, si el resalte es absurdo o si faltan dientes numerados para un cálculo (los indica por número).

## Límites que conviene conocer
- **Depende de la segmentación y de la numeración:** un margen mal marcado o un número equivocado cambian los resultados. Revisalos antes de confiar en el informe.
- **Las arcadas tienen que venir en oclusión.** Si cada una se escaneó por separado, resalte, sobremordida y líneas medias no tienen sentido (el programa solo puede advertirlo cuando el resultado es absurdo).
- **El espacio disponible usa la forma de arcada ajustada a los centros de los dientes**, no un arco ideal ni el hueso alveolar: con dientes muy rotados o desplazados es una aproximación. Si falta un primer molar no se calcula; si faltan otros dientes, el requerido solo suma los presentes y el resultado no es comparable.
- Las medidas son de las **coronas segmentadas**; no incluyen raíces ni cefalometría.
- Las referencias (Bolton, resalte y sobremordida de 2–3 mm) son valores generales de la literatura, no ajustados a tu paciente.
- Con escaneos reales todavía no se probó: se probó con arcadas sintéticas ideales (Bolton exacto, apiñamiento y espacios detectados, resalte, sobremordida, líneas medias corridas, ausencia de molar).

## Pruebas sugeridas en Windows
La parte de cálculo se probó con pruebas automáticas, pero esta ventana no se pudo compilar donde se escribió. Antes de usarla:
1. Abrir dos arcadas en oclusión, segmentar y numerar cada una con *Sugerir semillas* y *Numerar automático*.
2. Calcular y comparar con una medición manual de uno o dos dientes y del resalte.
3. Guardar el `.bsproj`, cerrar y reabrir: el caso (mallas, segmentación y numeración) debe volver.


---

# Setup, IPR, attachments, etapas y salida (5b a 5d)

Se abre con **Setup, etapas y salida...** en la ventana de análisis. Hace falta tener las arcadas segmentadas y numeradas (FDI). Tocá **Cargar los dientes de las segmentaciones**: cada diente pasa a un sólido cerrado con sus ejes locales y la encía queda aparte.

## Setup (pestaña Dientes)
- Elegí uno o varios dientes y movelos en sus **ejes locales**: mesial (+) / distal (−), vestibular (+) / lingual (−), extrusión (+) / intrusión (−), tip (+ la corona va hacia mesial), torque (+ la corona va hacia vestibular) y rotación sobre el eje largo. Campos numéricos con botones − / +; los ejes del primer diente elegido se dibujan en el 3D (rojo mesial, verde vestibular, azul largo).
- **Simetría:** el diente del otro lado recibe el mismo movimiento (la rotación, espejada). Selección múltiple, poner a cero, copiar al simétrico, deshacer y rehacer.
- Opcional: deformar la encía en la vista y mostrar el hueso del CBCT como referencia. **Fotos y radiografías...** abre el visor de imágenes del proyecto junto al setup.
- Límite: **no hay gizmo de arrastre con el mouse** (se mueve con los campos), y los giros son alrededor del centro de la **corona** (el escaneo no tiene raíz), así que un tip o torque grande también desplaza la raíz real.

## IPR y espacio
- Por cada contacto entre dientes vecinos se carga el desgaste en mm (la mitad de cada diente, con un corte plano en la cara de contacto). Hay un máximo por contacto (0,5 mm por defecto) que avisa si se supera.
- **Colisiones:** los dientes que se superponen (más de 0,15 mm) se ponen en rojo y se informa la profundidad. **Sugerir IPR** propone el desgaste que elimina cada superposición, limitado al máximo.
- **Barra de espacio** por arcada: disponible, requerido (restando el IPR) y discrepancia, con la clasificación de apiñamiento / espacios.

## Attachments, botones y cortes para elásticos
- Biblioteca: rectangular (3×2×1 mm), biselado, optimizado (elipsoide) y botón (Ø 2,4 mm). Se ubican en la cara vestibular a la altura elegida y siguen al diente. Aparecen en los modelos desde la etapa 1.
- **Corte para elásticos:** un escote en la línea de recorte del alineador, junto al diente elegido.

## Etapas
- Límites por etapa (por defecto traslación 0,25 mm, extrusión 0,20, intrusión 0,15, rotación 2°, tip 1,5°, torque 1,5°) y cuatro estrategias: **lineal**, **por tipo** (rotaciones → traslaciones → tip y torque → intrusión / extrusión, con solapamiento opcional), **alternado** y **ola** (los posteriores empiezan primero). Etapas finales de espera opcionales.
- **Posiciones intermedias** fijadas a mano en una etapa; el plan pasa por ellas y avisa cuando una etapa supera un límite.
- Control deslizante y **animación** del movimiento; tablas CSV (movimiento por etapa y posición acumulada) y resumen en texto.

## Salida
- **Modelos por etapa (STL):** dientes en su posición, attachments, encía deformada, **base plana**, **etiqueta** con paciente, arcada y número de etapa (bajorrelieve en la parte de abajo de la base, o relieve en la cara posterior), **línea de recorte** marcada como surco con los escotes para elásticos y, opcionalmente, **modelo hueco**. Se exportan todas las etapas de las dos arcadas a una carpeta, con el plan y las tablas, y se puede cancelar. Hay vista previa de la etapa actual.
- **Retenedor removible:** cáscara fina sobre la posición final, recortada en la línea de recorte. **Retenedor fijo:** alambre lingual de canino a canino con un parche por diente, como referencia de forma y posición.
- El caso completo (mallas, segmentación, movimientos, IPR, attachments, etapas, opciones de salida) se guarda en el `.bsproj`.

## Límites que conviene conocer (setup y salida)
- **Los modelos para termoformar son orientativos:** no se probaron con impresión ni con termoformado reales. La línea de recorte es aproximada (sigue el margen gingival, no una línea clínica). Verificá cada modelo y probá un alineador antes de usarlo.
- **No diseña el alineador:** exporta los modelos por etapa para termoformarlos.
- La **etiqueta** usa una tipografía de puntos de 5×7 (mayúsculas, números y signos comunes; los acentos pasan a la letra común). Para que salga bien, las letras tienen que medir al menos ~3 vóxeles: con un vóxel grueso conviene un texto más corto. La etiqueta en relieve sobre la cara posterior puede quedar parcialmente enterrada si el borde de la base es curvo.
- **Unir y vaciar son lentos** (vóxeles): con vóxel de 0,2 mm cada modelo tarda unos segundos a decenas de segundos; para 20–40 etapas y dos arcadas puede tardar varios minutos. Sin unir se arma más rápido pero no se pueden restar la etiqueta ni el recorte ni vaciar.
- Las colisiones se controlan con versiones simplificadas de los dientes (precisión del orden de décimas de mm) y la barra de espacio usa la misma forma de arcada aproximada del análisis.
- El escaneo solo tiene coronas: no hay raíces, ni hueso alveolar propio, ni control de la fenestración o la dehiscencia.
- La ventana de setup **no se pudo compilar ni probar a mano donde se escribió** (solo el cálculo de `Core/` tiene pruebas automáticas).

## Pruebas sugeridas en Windows (setup y salida)
1. Cargar los dientes, mover un incisivo (mesial, rotación) con la simetría activada y deshacer.
2. Mover un diente hacia otro: tiene que ponerse en rojo; probar *Sugerir IPR*.
3. Agregar un attachment y un corte para elásticos.
4. Calcular etapas, mover el control deslizante y reproducir.
5. Ver el modelo de una etapa y exportar todas las etapas con un vóxel de 0,3 mm para comprobar tiempos; abrir un STL en un programa de laminado y revisar base, etiqueta y recorte.
6. Guardar el `.bsproj`, cerrar y reabrir: el setup y las etapas tienen que volver.
