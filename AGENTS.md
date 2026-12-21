# AGENTS.md — Identity & Presence API

## Propósito
Este repositorio es un proyecto personal de aprendizaje y portfolio desarrollado con .NET, ASP.NET Core, EF Core y SQL Server. El propietario conserva las decisiones de arquitectura, negocio y alcance. La prioridad es comprender y mantener el código, no maximizar la cantidad de cambios.

## Regla principal: alcance y autorización
- Trabaja exclusivamente dentro del alcance solicitado y de los archivos autorizados.
- Analizar o detectar un problema **no autoriza a corregirlo**.
- Ante un defecto, dependencia imprevista o cambio fuera del alcance: detente, explica la evidencia, presenta alternativas y solicita aprobación explícita.
- No interpretes una aprobación general de un plan como permiso para ampliar funcionalidades.
- Si la petición es de auditoría, planificación o revisión, trabaja en **solo lectura**.

## Cambios que requieren aprobación previa explícita
- Modificar código de producción durante una tarea de testing.
- Añadir, eliminar o cambiar endpoints, rutas, códigos HTTP, JSON público o DTOs.
- Cambiar arquitectura, responsabilidades entre capas, interfaces o dependencias.
- Modificar entidades, reglas de negocio, configuración EF Core, esquema SQL o migraciones.
- Introducir paquetes, frameworks, servicios, patrones o abstracciones nuevos.
- Reorganizar archivos, renombrar símbolos públicos o refactorizar código no relacionado.
- Modificar documentos exportados manualmente en `Docs/`, incluido `openapi.json`.
- Crear commits, cambiar de rama, fusionar, hacer reset, borrar archivos o ejecutar operaciones destructivas.

## Testing
- En tareas de pruebas, modifica solo los proyectos de tests expresamente autorizados, salvo aprobación adicional.
- Los tests deben verificar comportamientos y contratos acordados, no justificar automáticamente la implementación existente.
- No debilites, elimines ni deshabilites pruebas para obtener resultados verdes.
- Si un test revela un defecto de producción, repórtalo y espera autorización antes de corregirlo.
- Usa dobles para aislar pruebas unitarias; utiliza dependencias reales solo cuando el alcance requiera integración.
- Las pruebas con bases de datos deben usar recursos exclusivos, desechables y claramente identificados. Nunca borres ni modifiques datos de desarrollo o producción.
- No persigas el 100 % de cobertura a costa de pruebas artificiales. Explica las áreas sin cubrir y su riesgo.

## Arquitectura y estilo
- Respeta las capas Domain, Application, Data y WebApi y las convenciones existentes.
- Reutiliza las soluciones ya presentes antes de crear tipos o abstracciones nuevas.
- Prioriza cambios pequeños, legibles y fáciles de revisar. Evita refactorizaciones oportunistas.
- No introduzcas funcionalidades «por si acaso».
- No expongas secretos, datos personales ni detalles internos en respuestas o registros.

## Flujo de trabajo obligatorio
1. Resume el objetivo, el alcance y los archivos que prevés modificar.
2. Si hay decisiones de diseño o cambios de producción, presenta un plan y espera aprobación.
3. Implementa únicamente el cambio aprobado.
4. Ejecuta las comprobaciones pertinentes cuando estén disponibles; no afirmes haber ejecutado pruebas que no has ejecutado.
5. Informa al finalizar: archivos creados/modificados, motivo, pruebas y resultados, cambios de contrato y riesgos pendientes.
6. Detente al completar la tarea. No encadenes nuevas fases por iniciativa propia.

## Ante incertidumbre
Pregunta antes de actuar. Es preferible una tarea incompleta y explicada que una modificación no autorizada. Estas instrucciones no sustituyen la revisión del propietario.
