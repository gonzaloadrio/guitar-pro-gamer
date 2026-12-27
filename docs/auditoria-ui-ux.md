# Guitar Pro Gamer · Auditoría de interfaz y experiencia

**Decisión recomendada.** Rediseñar primero una sesión de diez minutos con la guitarra en las manos. El jugador debe poder comprobar que el juego le oye, elegir una dificultad razonable, anticipar qué tocar, entender un fallo y repetir ese cambio concreto. Hoy puede hacer casi todo eso si ya conoce los controles, el lenguaje musical y la organización interna del programa. La interfaz le obliga a coordinar las tres cosas mientras aprende a tocar.

## Alcance y criterio

Revisión de la copia local de master sobre 600477c, incluidos los cambios pendientes. Capturas de Godot 4.8 .NET en español con perfil temporal, GPG_TEST=1, X11 virtual, renderizado por software y audio Dummy. Resolución principal de 1280 × 800 y segunda comprobación de biblioteca a 960 × 640. Ejemplos incluidos de notas y acordes. Marcadores y resultados simulados. Las cifras del ejemplo de resultados son ficticias. Los nombres de las imágenes de la galería corresponden a los apartados de este informe.

Las observaciones visuales describen las capturas. Los comportamientos atribuidos al código se identifican por archivo o método. Los efectos sobre personas y las propuestas son hipótesis de diseño. Quedan por medir la comprensión a distancia, la latencia real, la fiabilidad del detector con instrumentos y ruido, la fluidez en GPU, las bibliotecas grandes y el uso con personas zurdas o con dificultades visuales. No se hicieron pruebas de borrado.

**P0** implica riesgo de pérdida o una promesa básica incumplida. **P1** afecta a tocar, aprender o volver a intentarlo. **P2** mejora claridad, coherencia y acabado.

## 1. Riesgos que resolver antes de cambiar el aspecto

| Prioridad | Hallazgo y consecuencia | Criterio para darlo por resuelto |
|---|---|---|
| P0 | **Eliminar puede borrar archivos ajenos.** Cualquier .rsong de una carpeta añadida puede clasificarse como convertido. La confirmación promete borrar la canción y sus recursos, pero DoDelete recorre todos los archivos del directorio. Una creación propia tampoco tiene por qué tener un original recuperable. | Separar «Quitar de la biblioteca» y «Eliminar del disco». Identificar los recursos propiedad de la canción, mostrar el alcance y ofrecer recuperación. En una carpeta de prueba con dos canciones, una copia y un archivo ajeno, estos últimos deben sobrevivir. |
| P0 | **La pausa rompe el contrato de reproducción.** Abrirla para el reloj. Continuar solo cierra. Reiniciar borra la evaluación sin mover la posición ni arrancar. | En el compás 12, Continuar devuelve al 12 con preparación. Reiniciar vuelve al 1 o al inicio del bucle. Cerrar y volver deben tener una semántica definida. |
| P0 | **Una práctica parcial puede convertirse en marca de canción.** Se guardan precisión, estrellas, puntos y partidas antes de distinguir bucle y pasada completa. La clave distingue pista, pero omite modo, simplificación y velocidad. Un solo compás al 50 % puede dejar tres estrellas. | Conservar el progreso local y la XP de práctica. Identificar claramente las condiciones del récord. Ningún bucle, salto o pista simplificada debe sustituir la marca del reto completo original. |
| P0 | **La interfaz certifica una afinación que no ha medido.** En el primer uso sin señal aparece «Afinación correcta» y desaparece el acceso al afinador en la ficha. Compara la afinación requerida con un valor guardado o estándar por defecto. | Separar afinación requerida, configuración guardada y comprobación actual. Ofrecer siempre Afinar. Con la entrada desconectada jamás mostrar una verificación positiva de la guitarra. |
| P1 | **Se puede perder la pasada con un clic.** Al pulsar el área de desplazamiento se reinicia la evaluación antes de distinguir clic y arrastre. Al terminar, los eventos sin evaluar pueden contar como fallos de toda la pieza. | Un clic casual conserva la puntuación. Un salto deliberado informa del cambio a práctica y evalúa únicamente el tramo correspondiente. |
| P1 | **La repetición tapa lo que hay que repetir.** Al cerrar un bucle el reloj vuelve al principio inmediatamente y el resumen ocupa el centro durante seis segundos. En un bucle de cuatro pulsos a 80 ppm la vuelta dura tres segundos. | Tras varias vueltas cortas, todas las notas siguen visibles. Mostrar el cambio de precisión en el margen y reservar los detalles para la pausa. |

Evidencia en [SongCatalog.cs](../src/Songs/SongCatalog.cs#L232), [LibraryView.cs](../src/Ui/LibraryView.cs#L577), [SongEdit.cs](../src/Songs/SongEdit.cs#L243), [Dialogs.cs](../src/Ui/Dialogs.cs#L49), [PauseDialog](../src/Ui/Dialogs.cs#L137), [ResetRun](../src/Game/GameJudge.cs#L33), [RecordPass](../src/Game/GameJudge.cs#L368), [OnTrack](../src/Ui/AppParts.cs#L258), [ficha de afinación](../src/Ui/LibraryView.cs#L513), [ScrubBegin](../src/Ui/GameScreen.cs#L228), [SongPlayer.cs](../src/Game/SongPlayer.cs#L203) y [HudOverlay.cs](../src/Ui/HudOverlay.cs#L104).

## 2. Primer contacto y vuelta al juego · P1

**Conservar.** El menú tiene una selección grande, contraste claro, posición estable e iconos reconocibles. La estética de escenario oscuro y el título inclinado tienen personalidad. La navegación por cuerdas es una de las mejores ideas del proyecto. Bloquear Salir por rasgueo demuestra atención a los accidentes.

**Cambiar.** En el primer arranque ya aparece «Continuar» con Oda a la alegría porque RestoreLibrary carga el ejemplo. Al lado se ven cero canciones y cero partidas. «Tocar» abre un catálogo y la ficha empieza en «Escuchar». El primer recorrido promete acción tres veces sin explicar cuándo va a escuchar al jugador. Convertir, Ampli, Opciones y Ajustes tienen casi el mismo peso que practicar. La diferencia entre los dos últimos exige leer la letra pequeña. El área derecha queda disponible mientras las instrucciones de guitarra compiten por dos líneas al pie.

**Propuesta.** Distinguir primera visita y regreso. Primera visita con «Prueba tu guitarra», una cuerda al aire, confirmación visible y un primer ejercicio opcional. Mantener «Solo escuchar» y «Elegir canción» accesibles sin configurar hardware. Al volver, mostrar canción, sección, velocidad y último objetivo. Reservar «Continuar» para una sesión real. Contar «Canciones tocadas» si esa es la métrica. Agrupar herramientas y ajustes por tarea.

**Entrada y confianza.** Un dispositivo abierto no prueba que entra una guitarra. El medidor, la puerta de ruido, la compensación de latencia y el reinicio existen, pero quedan lejos de la decisión de empezar. Mostrar dispositivo, actividad y señal útil por separado. Ante silencio prolongado, ofrecer probar entrada, escuchar ejemplo o seguir sin evaluación. Si hay señal saturada o detección incierta, explicar qué ajustar antes de culpar al músico. Evitar obligar a recalibrar cada sesión.

Referencias en [Main](../src/Ui/Main.cs#L199), [RestoreLibrary](../src/Ui/AppParts.cs#L306), [GuitarMove](../src/Ui/Screens.cs#L136) y [Ajustes](../src/Ui/Dialogs.cs#L215).

## 3. Biblioteca y preparación · P1

**Conservar.** Buscar por acordes, afinación y densidad de notas responde a necesidades musicales reales. Favoritas, recientes, «Para mi guitarra», elección de pista, velocidad y cuenta previa permiten preparar una sesión sin abrir más ventanas. La ficha mantiene visible Tocar.

**Problemas observados.**

- Con cuatro ejemplos ya hay tres filas de búsqueda y filtros, cuatro acciones de gestión y ocho columnas. Se recortan títulos mientras queda vacía la mayor parte del listado. A 960 × 640 se estrechan más los textos. La primera decisión debería ser qué apetece tocar y qué se puede tocar hoy.
- El buscador enseña sintaxis avanzada antes de buscar. La ficha repite afinación, dificultad y pista, deja un hueco de portada vacía y requiere desplazamiento interno para leer datos. Las estrellas miden dificultad sobre cinco y logro sobre tres. Más estrellas pueden significar «más difícil» o «me ha salido mejor».
- La dificultad estimada, la versión elegida y la simplificación aplicada en Opciones son conceptos distintos. El jugador puede entrar en un arreglo diferente del que cree haber elegido. La ficha usa estadísticas generales incluso al elegir pista. Verificarlo con afinaciones mixtas.
- Ctrl+F abre otra biblioteca casi completa encima del juego. En la captura hay dos títulos, dos formas de cerrar y las acciones de administración disponibles en plena búsqueda. La ventana pide 1210 × 720 y el contenido 1170 × 650. Hay riesgo de recorte en ventana mínima.
- «Sin audio» junto a «Escuchar» genera dudas. Explicar si se oirá la guía sintetizada, una pista de acompañamiento o solo el metrónomo.

**Propuesta.** Lista principal con título legible, artista, dificultad verbal, duración y progreso. Ofrecer la tabla actual como vista avanzada para colecciones grandes. Mostrar filtros activos y un acceso a los demás. Elegir pista antes de describirla. En la ficha, una frase para cada modo, la ayuda aplicada y una acción concreta como «Aprender al 70 %». Buscar durante una partida debe permitir cambiar de canción y volver al punto anterior sin extraviar la sesión.

Referencias en [LibraryView](../src/Ui/LibraryView.cs#L129), [SearchDialog](../src/Ui/Screens.cs#L359) y [opciones de dificultad](../src/Ui/Dialogs.cs#L180).

## 4. Tocar y leer el mástil · P1

**Lo más valioso.** El mástil físico en primer plano relaciona pantalla e instrumento. La perspectiva da anticipación temporal. Las notas sostenidas, los números, la posición de mano, los diagramas y las secciones ofrecen varias vías de lectura. Ocultar los controles en reposo y consumir el primer clic para recuperarlos es un buen detalle. Mantener el color por cuerda, la inversión del orden y el zoom.

**El problema central es dónde mirar.** En el acorde actual hay que relacionar el diagrama de la izquierda, la letra en perspectiva, el traste inferior y las cuerdas del mástil. En Aprender el texto de la nota aparece arriba y el objetivo abajo. El jugador además mira su mano. Cada traslado de mirada cuesta tiempo y puede hacerle perder el siguiente ataque.

| Situación | Qué se ve y qué cambiaría |
|---|---|
| Primera nota | La pala orienta, pero el carril útil es estrecho. Las cuerdas continúan a la derecha sobre trastes casi negros. Enseñar primero cuerda, traste y momento de ataque con una demostración que pueda repetirse. Dejar clara la diferencia entre cuerda al aire, nota pisada y duración. |
| Acordes repetidos | Marcos, líneas de cuerdas al aire, nombres, dedos y flechas se acumulan en profundidad. Agrupar las repeticiones visualmente sin perder pulsos. Destacar el próximo cambio y los dedos que se mueven. Ofrecer un diagrama actual y otro siguiente con orden inequívoco. |
| Paso de nota a acorde | El color indica cuerda en el mástil y dedo en el diagrama. Un principiante puede transferir el código equivocado. Reservar el color musical para cuerdas y representar dedos con números y contornos independientes. |
| Ataque y devolución | En las capturas «PERFECTO · 8 ms» y varios «FALLO» pisan la trayectoria. Los mensajes viven 1,3 s y comparten anclaje. Sacar el texto del carril, mantener una señal breve en el punto de contacto y agrupar errores repetidos. |
| Racha y efectos | Combo, avisos, partículas y resumen pueden competir con la siguiente nota. Mantener la respuesta rítmica y reducir el movimiento periférico. Reservar celebraciones grandes para silencios o final. |
| Controles visibles | Cabecera, compases, interruptores, mezcla, velocidad, modo y transporte enmarcan la pista. Muchos textos pequeños y controles al mismo nivel. Al pausar, agrupar transporte, práctica y mezcla. Al tocar, conservar objetivo, posición de bucle y estado de entrada si falla. |
| Cambio de posición | La cámara sigue la zona de trastes. Probar saltos largos y cambios rápidos con usuarios antes de fijar el movimiento. Ofrecer referencia estable y anticipación del nuevo traste para quien pierda la orientación. |

**Prueba decisiva.** Congelar la imagen justo antes de un acorde y pedir al jugador que diga qué toca ahora, cuándo entra y qué viene después. Repetir a distancia de práctica, con controles ocultos y sin depender del color. Si duda, identificar cuál de esas tres respuestas falta antes de añadir otro indicador.

Referencias en [Highway3D](../src/Ui/Highway3D.cs#L518), [HudOverlay](../src/Ui/HudOverlay.cs#L33), [GameScreen](../src/Ui/GameScreen.cs#L188) y [GameWidgets](../src/Ui/GameWidgets.cs).

## 5. Qué enseña y qué premia cada modo

### Escuchar · P1

Útil para descubrir el ritmo, preparar la mano y practicar sin juicio. Dejar claro qué sonará antes de iniciar. El modo queda seleccionado por defecto en biblioteca y comparte buena parte del aspecto de Reto. Un principiante puede tocar esperando una respuesta que nunca llega. Mantener una identificación discreta de «Escucha libre» y permitir pasar a practicar desde el compás actual.

### Aprender · P0 para la evaluación, P1 para la ayuda

**Conservar** la espera sin presión y las instrucciones «Toca cuerda 2 · traste 1». Es la parte que mejor traduce el juego a una acción física.

- Si se toca otra nota muy alejada o el acorde no se reconoce, CheckWait puede mantener la espera sin explicar el rechazo. La corrección explícita de desafinación cubre un intervalo limitado. Tras varios intentos, distinguir silencio, señal ambigua y nota distinta. Mostrar lo detectado solo con confianza suficiente. Ofrecer «Oír ejemplo», «Ver posición» y «Saltar por ahora».
- La interfaz permite configurar cuenta previa y muestra Metro y Guía activados. WaitMode omite la cuenta, los clics normales, la guía automática y el acompañamiento. Adaptar los controles al modo y explicar la pausa musical. Una referencia bajo demanda tiene especial valor aquí.
- **Un ejercicio de diez acordes correctos puede recibir 75 % y una estrella.** Cada acorde aceptado en CheckWait parte de «good», con peso 0,75. Diez por 0,75 dividido entre diez da 75 %. La segunda estrella requiere 80 %, la tercera 92 % y la subida automática de velocidad 90 %. El jugador no puede alcanzarlas en esa pasada aunque el detector acepte todo a la primera. En cambio, los intentos rechazados durante la espera pueden quedar invisibles en el resultado.
- Medir objetivos superados, cuántos salieron al primer intento y qué transición necesitó más tiempo. Reconocer completar el ejercicio y proponer volver a intentar un cambio. Separar esa medida de la precisión rítmica.

### Reto · P1

**Conservar** la distinción entre anticiparse, llegar tarde, desafinar y hacer sonar cuerdas extra. Es información útil que ya produce el juego. Racha, multiplicador y puntos dan tensión.

- La precisión es una media ponderada. Una nota «Bien» vale 75 % para precisión y 70 puntos antes del multiplicador. El indicador necesita una explicación accesible en pausa. Mostrar por separado notas acertadas y calidad temporal.
- Evitar presentar los milisegundos como instrucción principal. «Entra un poco antes» es útil si se observa un patrón fiable. Si toda la sesión tiene el mismo desfase, ofrecer revisar la compensación de latencia.
- Si no se detecta nada, al final ya se evita registrar una pasada de fallos. Adelantar esa protección al momento en que la señal desaparece. Distinguir problemas técnicos de una nota omitida sin detener cada silencio musical.

Referencias en [CheckWait](../src/Game/GameJudge.cs#L191), [GameSession](../src/Game/GameSession.cs#L36), [SongPlayer](../src/Game/SongPlayer.cs#L111), [acompañamiento](../src/Ui/AppParts.cs#L53) y [subida de velocidad](../src/Game/GameJudge.cs#L411).

## 6. Pausa, repetición y resultados · P1

**Conservar.** Selección de compases sobre la línea temporal, cambios de velocidad, secciones, mapa de rendimiento, mejores marcas y progreso persistente. El juego ya sabe qué fragmentos cuestan más. Esa información debería decidir la siguiente acción.

**Pausa.** Once filas casi idénticas. Reiniciar, abrir un archivo y editar la canción compiten con reanudar. Propuesta de primera capa con Reanudar, Repetir sección, Reiniciar y Cambiar canción. Añadir velocidad y acceso a sonido. Llevar edición y gestión a la ficha. Permitir seleccionar el bucle mediante dos marcas sin arrastrar. Mostrar límites, duración, velocidad y una salida evidente. Validar que el final nunca preceda al inicio y que el rango pertenezca a la pista. Los límites actuales admiten hasta 999 y el reproductor recorta cada extremo por separado.

**Resultados.** El titular «¡PERFECTO! Dominada» se asigna desde el 92 %. Puede coexistir con fallos y compases rojos que requieren repaso. «Nuevo récord» depende de puntos mientras el mensaje contiguo compara precisión. Al subir de nivel la barra animada termina en un 5 % fijo. El mapa depende del color, agrupa fallos diferentes y pide recordar números de compás y buscar Opciones. La cifra más importante para aprender termina en la línea más pequeña.

**Propuesta.** Una frase verificable, una mejora y una acción. Ejemplo ilustrativo para el resultado simulado de la galería.

> **93 % de precisión · 3 compases para repasar**\
> Has mejorado 13 puntos porcentuales. Empieza por el compás 7.\
> **Practicar 6–8 al 75 %** · Repetir canción · Volver a canciones

El mapa debería permitir seleccionar cualquier tramo, escuchar el ejemplo y empezar con un compás de preparación. Al mejorar, ofrecer volver al tempo anterior o reanudar la canción. Conservar XP y celebración en segundo plano. No inferir el motivo musical de un fallo solo a partir de un porcentaje.

Referencias en [OptionsDialog](../src/Ui/Dialogs.cs#L183), [SetLoop](../src/Game/SongPlayer.cs#L90) y [ResultView](../src/Ui/Screens.cs#L249).

## 7. Herramientas, accesibilidad y acabado

| Área | Qué conservar | Qué resolver |
|---|---|---|
| Afinador · P1 | Pala, referencia de cuerda gruesa, instrucción por pasos, silencio del ampli y zona central. | «Tu guitarra está afinada» y «Esperando a que toques» conviven. Etiquetar objetivo y medición, mostrar dirección de ajuste y confirmación por cuerda. Volver a la canción elegida conservando su configuración. |
| Entrenador · P1 | Dos diagramas grandes, nombres musicales, tempo y pulsos. Es una composición más clara que la ficha de biblioteca. | Abrirlo desde una transición problemática con acordes y tempo precargados. Explicar dedos, círculos y cruces al primer uso. Señalar dedo común y siguiente movimiento. |
| Ampli · P2 | Presets y edición inmediata. | Nueve deslizadores similares dan el mismo peso a entrada, timbre y volumen. Agrupar por función, mostrar saturación y permitir comparar o revertir. Separar borrar de guardar. |
| Configuración · P1 | Medidor, selección de dispositivos, idioma, orden de cuerdas, colores y rendimiento. | Unificar Ajustes y Opciones con categorías de sonido, juego, imagen y accesibilidad. Separar preferencias globales de decisiones de esta canción. Explicar qué se guarda. |
| Importación · P2 | Arrastrar archivos, conversión por lotes y elección de destino. | Dar una entrada común para añadir música. Traducir el estado de vgmstream y ffmpeg a consecuencias concretas. Indicar resultado por archivo y facilitar abrir lo importado. |
| Editor · P2 | Rejilla por cuerda, reproducción, deshacer, nota seleccionada y sincronización de audio de oído. | El pie contiene un manual de atajos en letra pequeña. Mostrar ayuda contextual y destino de guardado antes de editar. Distinguir crear copia y sobrescribir. Hacer reversible el ajuste de sincronía. |
| Teclado y guitarra · P1 | Menú con flechas, rasgueo y protección de Salir. | GuitarNav solo funciona en el menú. Numerosos botones usan FocusMode.None. Godot avisa que Repetir no puede recibir el foco solicitado. Dar foco visible y restaurarlo al cerrar. Probar una sesión completa con teclado. Ofrecer control opcional de tres acciones en pausas y resultados con protección contra activaciones accidentales. |
| Lenguaje · P2 | Español extenso, nombres de notas y términos musicales familiares. | Sustituir «Metro» por «Metrónomo», aclarar «pasada», distinguir tempo de velocidad relativa y unificar ppm/BPM. Nombrar dificultad con palabras y reservar estrellas para logro. |
| Percepción · P1 | Contraste del cian sobre oscuro, símbolos y números además del color. | Los grises secundarios, los trastes alejados, las casillas y las leyendas pierden presencia a distancia. Ofrecer escala de lectura, contraste alto, movimiento reducido y claves de forma. Verificar los dos idiomas, títulos largos y foco sin ratón. |

La dirección artística mezcla tres registros. El menú usa tipografía deportiva, el escenario usa luz y profundidad y el resto parece una aplicación de gestión con paneles azul oscuro. Mantendría la oscuridad y la identidad musical. Reservaría el cian para selección y acción, el oro para logros y los colores de cuerda para tocar. Reduciría bordes anidados, texto en cursiva y decoración en el área de lectura. El editor sí admite más densidad porque se usa de cerca y con las manos libres.

Referencias en [UiSkin](../src/Ui/UiSkin.cs#L144), [foco de resultados](../src/Ui/Screens.cs#L303), [ToolDialogs](../src/Ui/ToolDialogs.cs), [ConverterDialog](../src/Ui/ConverterDialog.cs) y [SongEditor](../src/Ui/SongEditor.cs). La apertura de audio mediante depuración fuera del editor produjo una excepción en Fill. Desde el editor se mostró correctamente. Es un problema del recorrido de prueba y no queda demostrado como fallo del uso normal.

## 8. Orden de rediseño y validación

1. **Proteger datos y definir reglas.** Borrado seguro, pausa, reinicio, condiciones de récord y evaluación de Aprender. Añadir pruebas automáticas con carpetas temporales y sesiones sintéticas.
2. **Prototipar una sesión completa.** Entrada, una cuerda, un cambio de acorde, error, repetición y vuelta a la canción. Usar material incluido. Comparar dos distribuciones del mástil antes de invertir en acabado del menú.
3. **Diseñar preparación y regreso.** Inicio nuevo y recurrente, biblioteca breve y avanzada, ficha por pista, afinador y controles sin ratón.
4. **Unificar el resto.** Componentes comunes, accesibilidad, ajustes, importación, editor y animaciones. Conservar las funciones avanzadas aunque cambien de ubicación.

### Pruebas que deben decidir si la nueva interfaz funciona

| Escenario | Señal de éxito propuesta |
|---|---|
| Principiante con guitarra conectada | En menos de un minuto obtiene la primera nota reconocida sin consultar instrucciones externas. Medir aparte el tiempo que requiere configurar el equipo. |
| Entrada equivocada o desconectada | Identifica el problema y llega a la selección de entrada sin recibir una falsa verificación ni una mala nota. |
| Persona que vuelve con ambas manos ocupadas | Reanuda el mismo tramo, pausa y repite desde resultados sin buscar el ratón. Registrar cuántas veces suelta el instrumento. |
| Acordes densos a distancia habitual | Identifica el acorde actual, el siguiente y el pulso de cambio. Repetir con movimiento reducido y colores difíciles de distinguir. |
| Fallo repetido en Aprender | Puede explicar qué esperaba el juego, qué detectó y cómo volver a intentarlo o saltarlo. |
| Bucle de un compás durante diez vueltas | Ningún resumen oculta la próxima entrada. El récord de canción se mantiene intacto. |
| Fin de reto con tres compases débiles | En una acción entra al tramo sugerido y luego puede volver a la canción. |
| Biblioteca extensa y ventana mínima | Con títulos largos en inglés y español, encuentra pista, modo y acción principal sin recortes críticos. Probar también en 16:9 y a escala ampliada. |

Estos son objetivos para validar con músicos, no resultados medidos. La métrica principal propuesta es el tiempo entre entender un fallo y volver a practicarlo correctamente.
