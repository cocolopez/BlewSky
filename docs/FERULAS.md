# Módulo Férulas (etapa 3)

Se abre desde **Módulo → Férulas** (botón *Diseñar férula...*) o **Herramientas → Diseñar férula oclusal / placa...**. Usa solo mallas (STL, PLY u OBJ): no necesita CBCT. Es una ayuda de diseño: **revisá siempre la férula y probala sobre un modelo impreso antes de usarla en un paciente.**

## Flujo
1. **Abrir arcada a ferulizar** (superior o inferior). Opcional: **arcada opuesta** (para las indentaciones, la dimensión vertical y los contactos).
2. **Dirección de inserción** (la dirección en que se retira la férula): eje + inclinación, o *Sugerir dirección* (la que deja menos superficie mirando hacia atrás; es aproximada). En *Ver en la arcada → Mapa de socavados* se pinta en verde lo que no tiene socavado, amarillo poco y rojo lo que el blockout va a rellenar, y se informa el porcentaje de superficie con más de 0,1 mm de socavado.
3. **Límite**: curva CERRADA dibujada con clics sobre la malla (vestibular, lingual o palatino y cierre distal). *Borde festoneado* sigue las alturas de la curva; *borde recto* corta en un plano a la altura media (se puede subir o bajar el borde). *Herradura* cubre solo los dientes; *Placa completa* cubre todo lo que queda dentro de la curva.
4. **Cáscara**: espesor mínimo (2 mm por defecto), holgura entre los dientes y la férula (0,10 mm) y tamaño de vóxel (0,15 mm recomendado). Superficie oclusal: *plana* (sobre la cúspide más alta), *plana con rampas caninas* (cuña simple, hay que marcar los caninos), *con indentaciones del antagonista* (la arcada opuesta deja su huella en la posición actual o, en la versión dinámica, en todo el barrido de excursiones) o *siguiendo la anatomía* (cáscara pareja).
5. **Dimensión vertical y articulador**: apertura (mm a lo largo de la dirección de retiro), giro sobre un eje de bisagra aproximado (típicamente 80–100 mm hacia atrás) y excursiones (protrusiva, laterales, apertura). Vistas de **contactos**: arcada–antagonista y férula–antagonista (rojo toca, amarillo 0,5 mm, verde 1,5 mm, azul 3 mm o más).
6. **Generar**, **Exportar STL** o **Agregar al proyecto** (queda en el 3D principal y en el `.bsproj`).

## Cómo funciona (para quien lo quiera revisar)
Las alturas de la superficie vista desde el lado de retiro forman un mapa; con él se arma un bloque sólido (los dientes más todo lo que queda debajo de la superficie visible: eso es el **blockout** de los socavados). La férula es la cáscara que queda entre el bloque ensanchado en la holgura y el bloque ensanchado en holgura + espesor, cortada por el borde elegido. Código en `Core/Splint.cs`; ventana en `SplintWindow.cs`.
Pruebas automáticas con una arcada sintética: espesor y holgura exactos sobre la cúspide, plano oclusal parejo, borde recto y festoneado, indentaciones del antagonista y, con vóxel de 0,15 mm, ningún vértice del diente queda atrapado al retirar la férula en la dirección de inserción.

## Verificación del ajuste (automática)
Al terminar, el programa mide sobre la arcada real: la **holgura mínima** entre los dientes y la cara interior de la férula, cuántos puntos de la arcada quedarían dentro de la férula y cuántos **quedarían atrapados al retirarla** en la dirección de inserción (se prueba con desplazamientos de 0,3 / 1 / 3 mm). El resultado aparece en el mensaje y, si hay puntos atrapados, se avisa con qué cambiar (vóxel más fino, otra dirección, más holgura). En las pruebas con una arcada sintética la holgura real quedó entre 0,07 y 0,2 mm para 0,1 mm pedidos, siempre sin contacto: el error del cálculo es hacia el lado seguro (la pared del blockout puede quedar hasta una celda de 0,12 mm más afuera, nunca adentro del diente).

## Articulador y excursiones
El articulador es **paramétrico** (guía condílea 35°, Bennett 12°, distancia entre cóndilos 100 mm: promedios editables, **no los de tu paciente**). Mueve la arcada opuesta como cuerpo rígido en protrusiva, lateralidad derecha / izquierda (el cóndilo del lado de trabajo gira y se corre lateralmente por Bennett; el otro avanza, baja y va hacia adentro) y apertura. Hay que indicar si la férula va en la arcada superior o inferior y hacia dónde es "atrás". Con **indentaciones dinámicas** la superficie oclusal queda con la huella del barrido de la arcada opuesta en reposo + protrusiva + laterales hasta el recorrido pedido, para que la férula no interfiera en esas excursiones.

## Límites que conviene conocer
- **No hay registro real del paciente:** los movimientos mandibulares reales (trayectorias condíleas medidas, registros de mordida, escaneo facial / cinemática) no se pueden obtener de dos mallas; el articulador usa valores promedio y es una aproximación. Ajustá las rampas y los contactos en boca.
- **El ajuste es del orden del tamaño de celda / vóxel:** con el vóxel por defecto (0,15 mm) la holgura real puede variar unas centésimas a décimas respecto de la pedida (el programa informa la medida). Mallas muy grandes agrandan el vóxel solas para no quedarse sin memoria (se avisa) y pueden tardar varios minutos y bastante memoria; el cálculo de distancias ahora usa todos los núcleos del procesador.
- **La anatomía oclusal automática es limitada:** el plano oclusal es plano; las rampas caninas son una cuña simple (alto, largo y ancho editables) que hay que ajustar en boca.
- La dirección sugerida es una aproximación; mirá siempre el mapa de socavados.
- Si la curva del límite deja la superficie por debajo del borde, no se genera nada: revisá la curva y la dirección.
- **Probá siempre la férula impresa sobre un modelo** antes de usarla en un paciente.

## Pruebas sugeridas en Windows
La parte de cálculo se probó con pruebas automáticas, pero esta ventana no se pudo compilar donde se escribió. Antes de usarla:
1. Abrir una arcada, ver el mapa de socavados en dos direcciones distintas.
2. Dibujar el límite, generar con vóxel 0,25 (rápido) y mirar el resultado; repetir con 0,15.
3. Cargar la arcada opuesta, abrir 2 mm y ver el mapa de contactos.
4. Generar con indentaciones y exportar el STL; abrirlo en otro programa.
