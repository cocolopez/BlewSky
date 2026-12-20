# Editar malla (etapa 1)

Se abre desde **Herramientas → Editar malla...**, desde el módulo **Herramientas** o con el botón **Editar malla...** de cada modelo en la pestaña *Proyecto*. Es una ventana aparte con su propio visor 3D (botón derecho gira, rueda acerca). Trabaja sobre una copia: el original no cambia hasta que uses *Reemplazar el original* o *Agregar al proyecto*.

Arriba: elegir el modelo (escaneo, guía, modelos del proyecto o un archivo STL/PLY/OBJ con *Abrir archivo...*), **Deshacer / Rehacer**, **Exportar STL...** (binario), **Agregar al proyecto** (queda como modelo nuevo, visible en el 3D y guardado en el `.bsproj`) y **Reemplazar el original** (guía y modelos del proyecto; el escaneo alineado no se reemplaza para no perder la alineación: se agrega como modelo).
Abajo siempre se ve el **conteo de triángulos**, si la malla es **hermética** (cerrada) o cuántas aristas abiertas tiene, las medidas y el volumen. Las caras que miran al revés se ven **anaranjadas**.

| Sección | Qué hace | Notas |
|---|---|---|
| Reparar | *Reparar escaneo en un paso*: suelda vértices, quita islas, cierra agujeros, orienta normales y suaviza levemente. También por separado: cerrar agujeros, quitar islas, quedarse con la parte mayor, orientar normales | El tamaño máximo de agujero (perímetro en mm) evita cerrar la base abierta de un escaneo; con 0 se cierra todo |
| Suavizar | Taubin (conserva el volumen) o Laplaciano; pasadas e intensidad ajustables | |
| Recortar | Con un plano (eje, posición, lado, tapar el corte) o con una **curva dibujada** sobre la malla (conservar dentro / fuera) | La curva se proyecta en la dirección en que estás mirando; el borde queda con la resolución de la malla. Si el plano atraviesa un cuerpo hueco, la tapa cubre también la cavidad |
| Cerrar base | Distancia positiva: la base queda por debajo del punto más bajo (se extienden las paredes del borde abierto y se tapa). Negativa: el plano corta el modelo y se tapa | Elegir hacia qué eje está la base |
| Quitar brackets / attachments | Clic sobre el elemento: borra una zona esférica (radio en mm) y rellena la superficie de abajo siguiendo el contorno de alrededor | Con el modo activo cada clic izquierdo actúa; se deshace. El relleno es una superficie suave: en dientes con relieve fino conviene un radio justo |
| Reducir triángulos | Decimación por error cuádrico; cuida los bordes y evita dar vuelta triángulos | |
| Vaciar | Pared de espesor configurable, drenajes opcionales (cantidad y diámetro, en la parte más baja según el eje elegido) y relleno interno opcional: panal, triángulos o retícula (celda y grosor) | Necesita malla hermética. Con drenajes o relleno el resultado se vuelve a mallar por vóxeles (pierde detalle más fino que el vóxel). Las aristas no-manifold que deja la extracción por vóxeles se limpian solas (se vuelven a cerrar los huecos); con paredes muy finas respecto del vóxel puede quedar algún defecto, por eso se pide un vóxel de 1/3 del grosor o menos |
| Unir mallas | Unión simple (juntar), unión / resta / intersección booleana por vóxeles, con otro modelo o con un archivo | Las booleanas necesitan mallas cerradas y pierden detalle más fino que el vóxel |

## Límites que conviene conocer
- Las operaciones por vóxeles (booleanas, vaciado con relleno o drenajes) dejan la superficie con la precisión del tamaño de vóxel elegido (por defecto 0,25–0,3 mm). Con mallas muy grandes el programa agranda el vóxel solo para no quedarse sin memoria.
- El relleno de agujeros y el borrado de zonas **inventan** superficie: la forma que aparece debajo es una estimación suave, no la anatomía real. No usar para decidir nada clínico sin verificar.
- Una guía fabricada a partir de una malla editada debe comprobarse igual sobre un modelo (ver `docs/VALIDACION.md`).

## Pruebas sugeridas en Windows
Esta etapa se probó con pruebas automáticas de la parte de cálculo (`Core/`), pero la ventana no se pudo compilar en el entorno donde se escribió. Antes de usarla:
1. Abrir un STL de escaneo, mirar el conteo y si es hermético.
2. *Reparar escaneo en un paso*, *Deshacer*, *Rehacer*.
3. Dibujar una curva de 4–6 puntos, *Conservar dentro*.
4. *Quitar zona* sobre una protuberancia, verificar el relleno.
5. *Cerrar base* + *Vaciar* con 1 drenaje, exportar STL y abrirlo en otro programa.
