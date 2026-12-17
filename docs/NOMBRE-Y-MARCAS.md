# Nombre, marcas e identidad: revisión

> Esto es una revisión técnica hecha leyendo el código y mirando las imágenes. **No es asesoría legal.** Para decidir el nombre definitivo conviene consultar a un profesional de propiedad intelectual de tu país.

## 1. Qué se revisó y qué se encontró
- **Código, textos y documentación:** se buscaron menciones a otros programas. Solo había referencias descriptivas en comentarios y en el README ("inspirado en…", "estilo…"); se reemplazaron por texto neutro. No se encontró texto copiado de otro programa.
- **Logos e íconos** (`Assets/`, `installer/`): se revisaron `logo-horizontal@1x.png` y `banner-claro.png`. Son un cubo azul con un implante y la palabra "blewsky" en dos azules; no se ve un logo ajeno copiado. No tuve acceso al logo de otros programas para compararlo: conviene que lo compares vos a ojo.
- **Archivos de fabricantes:** el repositorio no incluye STL, imágenes ni catálogos oficiales.
- **Catálogo interno** (`Catalog.cs`, `Sleeves.cs`): trae nombres de marcas y modelos de implantes y manguitos con medidas orientativas, y una entrada con el nombre de un sistema de guía comercial. Nombrar una marca para indicar compatibilidad suele ser un uso descriptivo, pero es la parte con más riesgo de ruido en un proyecto libre. Opciones: (a) dejarlo como está, con el aviso de "medidas orientativas" que ya tiene; (b) pasar esas entradas a un archivo opcional fuera del programa y dejar por defecto solo `Libraries/implantes/implantes-genericos.json`. No lo cambié para no romper lo existente: es una decisión tuya.

## 2. El nombre "Blewsky"
**Recomendación: cambiarlo.** "Blewsky" se pronuncia igual que "Blue Sky" y el programa es del mismo rubro (planificación de implantes), con paleta azul y un diseño de interfaz parecido. Eso aumenta la posibilidad de confusión con productos existentes con nombre parecido, aunque las letras no sean idénticas. Aunque sea una inspiración o un guiño, eso no alcanza como protección en un producto de salud: los usuarios podrían creer que están relacionados.

### Criterios para elegir otro nombre
- No sonar igual ni parecido a un programa dental existente.
- Que no sea una marca registrada en odontología / software médico (clases 9, 10, 42 y 44 de la clasificación de Niza) en los países donde se distribuya.
- Que haya dominio y nombre de repositorio libres.
- Fácil de escribir y pronunciar en español e inglés.

### Ideas (sin verificar disponibilidad)
Implantario, Osteo3D, Plano Abierto, Alveolo, Aliso Dental, Pivote 3D. Son solo ideas: **ninguna fue buscada en registros de marcas ni en internet**; hay que chequearlas antes.

### Dónde cambiar el nombre si se decide
- `ImplantPlan.csproj` (`AssemblyName`, `Product`), `installer/Blewsky.iss` (nombre, URLs, `AppId` se mantiene), `README.md`, ventanas (`Title`), splash y bienvenida, textos del informe PDF, `Assets/` (logo, banner, íconos) y `.github/workflows/build.yml` (nombres de artefactos).
- El espacio de nombres interno `ImplantPlan` y la carpeta de datos `%AppData%\ImplantPlan` pueden quedar así para no perder los datos de los usuarios.

## 3. Buenas prácticas
- No usar el nombre de otro programa en el texto del programa, la web o el README para promocionarse ("alternativa a X" se puede decir solo de forma descriptiva y verdadera).
- Mantener el aviso "No es un dispositivo médico certificado. Uso bajo responsabilidad del profesional." visible en el primer inicio, en Ayuda y en los informes.
