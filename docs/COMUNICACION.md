# Comunicación, informes y exportación (etapa 10)

Menú **Herramientas → Comunicación, informes y exportación...**.

Pendientes y límites:
- Textura facial solo en OBJ; un PLY se carga sin textura ni color.
- Las tablas salen de cada módulo: implantes, ortodoncia, IBT, prótesis, coronas y cefalometría (esta última con su ventana abierta). Una plantilla guardada antes no tiene las etiquetas nuevas: agregarlas.
- Los soportes son columnas rectas bajo los puntos más bajos de cada celda, sin análisis de voladizos.
- El build de GitHub Actions incluye `ffmpeg.exe` (vía Chocolatey) en el instalador y el portable. Ese binario es GPL: al distribuirlo hay que acompañar su licencia y el acceso al código fuente.
- El visor muestra las mallas principales del proyecto, no los trabajos de prótesis, coronas ni cráneo.
- Sin probar en Windows.
