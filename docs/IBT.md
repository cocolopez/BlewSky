# Cementado indirecto (etapa 6)

Menú **Herramientas → Cementado indirecto (IBT)...**. Usa las arcadas ya segmentadas y numeradas en Ortodoncia.

1. Cargar dientes; opcionalmente cargar la biblioteca (JSON, ver `Libraries/brackets/ejemplo.json`; `stl` relativo al JSON).
2. *Colocar en todos* (hasta el primer molar) y ajustar cada diente.
3. Generar la cubeta y exportar `brackets.stl` y `cubeta.stl`.

STL de bracket: X mesial, Y hacia afuera (base en Y = 0), Z hacia incisal.

Límites: la prescripción arranca en cero; el torque inclina el bracket pero no compensa la base; el eje de retiro es la perpendicular al plano oclusal y las retenciones se bloquean barriendo la cavidad (no se puede inclinar a mano); la ventana no se compiló en Windows.

Pruebas: colocar en una arcada, ver que los brackets apoyen en vestibular y lingual, generar la cubeta, reabrir el `.bsproj`.
