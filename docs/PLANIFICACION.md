# Planificación avanzada (etapa 2)

Todo está en el menú **Implantes** (y **Herramientas → Importar biblioteca**). Son ayudas: el profesional verifica siempre.

## Avisos en tiempo real
Cada vez que movés, agregás o cambiás un implante se controla:
- **Implante – implante:** distancia entre bordes.
- **Implante – nervio:** distancia entre el borde del implante y el borde del conducto (el diámetro es el que cargaste para el nervio).
- **Implante – pared ósea:** espesor de hueso que queda alrededor del implante, medido en el volumen en cortes perpendiculares al eje (solo donde el eje está en hueso). Se informa si la pared más fina es **vestibular, lingual** o mesial/distal (vestibular = el lado que mira hacia afuera del arco). Una pared de 0 o negativa significa perforación.
- **Implante – seno / fosa nasal:** distancia a la cavidad trazada (ver abajo). Es una estimación conservadora (se mide al borde del vóxel).

El implante se pinta de **rojo** (no recomendable / invade) o **amarillo** (precaución) en el 3D y en los cortes. En la barra de estado aparece "● N avisos de planificación"; un clic abre el panel con el detalle. Las distancias (rojo y amarillo de cada control, el umbral de hueso en HU) se cambian en *Avisos de planificación: distancias...* y se recuerdan (`planificacion.json`). Valores de partida: nervio 2 / 3 mm, entre implantes 1,5 / 3 mm, pared ósea 0,5 / 1,5 mm, cavidad: rojo si invade, amarillo a menos de 1 mm.
Como la escala de los CBCT cambia entre equipos, si aparecen avisos de pared ósea que no corresponden, ajustá el umbral de hueso (HU).

## Seno maxilar y fosa nasal (trazado asistido)
*Trazar seno maxilar* o *Trazar fosa nasal*: marcá **3 puntos adentro del aire** de la cavidad, en cortes distintos. El programa crece una región de aire (menor a −400 HU) limitada a 40 mm alrededor de los puntos y con protección contra fugas por pasos angostos (por ejemplo el ostium). Muestra la cavidad (celeste translúcida), el **piso del seno** (verde) y su volumen. Si la región llega al límite de la zona de trabajo, avisa de una posible fuga: marcá los puntos más adentro o revisá el trazado. Los puntos se guardan en el plan y el trazado se rehace al abrirlo.

## Tipos de guía
*Tipo de guía* carga valores de partida (espesor, holgura, umbral, cobertura) que se pueden cambiar en las cajas habituales:
| Tipo | Apoyo | Espesor | Cobertura |
|---|---|---|---|
| Dentosoportada | dientes (escaneo alineado; sin escaneo, el volumen) | 3,0 mm | 14 mm |
| Mucosoportada | mucosa (escaneo de la encía o superficie blanda) | 3,5 mm | 15 mm |
| Osteosoportada | hueso del volumen (con colgajo) | 3,0 mm | 9 mm |
Si no elegís ningún tipo, la guía se genera como antes.

## Plano de reducción ósea
*Plano de reducción ósea...*: altura, inclinación sagital y coronal, y qué lado se conserva. El hueso 3D se recorta, los avisos de pared ósea tratan lo reducido como aire y **la guía se apoya sobre el hueso ya reducido** (aplica a la guía calculada desde el volumen; la guía sobre escaneo no cambia). *Plantilla de verificación de la reducción* genera una placa en arco, con la cara inferior justo sobre el plano, que se apoya sobre el hueso reducido para comprobar el nivel. Se agrega al proyecto como modelo.

## Guía apilable
*Guía apilable...* genera una **base** (la guía actual más un collar y pines sobre cada manguito) y **N niveles** (1 a 5) que se encastran uno sobre otro con pines asimétricos (entran de una sola manera). Cada nivel tiene el orificio guía de una fresa del kit y los niveles unen los implantes con un puente. Las piezas se agregan al proyecto y se pueden exportar como STL. El resultado se vuelve a mallar por vóxeles (0,15 mm por defecto); la base se une con la guía por unión simple (superposición), algo que los programas de laminado resuelven. **Imprimir y probar siempre las piezas sobre un modelo antes de usarlas.**

## Kit de fresas y secuencia de fresado
*Kit de fresas y secuencia de fresado...* elige el kit y la densidad del hueso. La última fresa es la mayor del kit que no supera (diámetro del implante − subpreparación: 0,7 / 0,4 / 0,2 mm para hueso blando / medio / duro). Para cada fresa se indica el diámetro, la profundidad desde la plataforma, la profundidad **con guía** (desde el borde superior del manguito, sumando la altura de llave del kit) y la longitud de fresa del kit que alcanza (con aviso si ninguna llega). La secuencia va en el **informe PDF**. El kit genérico que trae el programa es **solo un ejemplo, no es de ningún fabricante**: cargá las medidas de tu kit en `kits.json` o importalo. La secuencia del fabricante del implante siempre manda.

## Importar biblioteca desde una carpeta
*Herramientas → Importar biblioteca desde una carpeta...* lee los JSON de la carpeta (catálogo de implantes, de manguitos o de kits: se detecta cuál es) y copia los STL que mencionen a la carpeta de datos. Se suma a lo que ya tenés: si hay un modelo con la misma marca y nombre, se actualiza. Formatos en `Libraries/README.md`.

## Pruebas sugeridas en Windows
La parte de cálculo se probó con pruebas automáticas, pero esta integración con la ventana no se pudo compilar donde se escribió. Antes de usarla:
1. Colocar dos implantes cerca: deben ponerse amarillo / rojo y aparecer el aviso.
2. Trazar el seno con 3 clics y ver el volumen y el piso; probar con un implante que entre al seno.
3. Elegir *Mucosoportada* y generar la guía; comparar con la dentosoportada.
4. Definir un plano de reducción y generar la guía desde el volumen.
5. Generar la guía apilable, exportar los STL y ver el informe PDF con la secuencia de fresado.
