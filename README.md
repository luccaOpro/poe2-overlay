# PoB Overlay

**[Descargar 0.17.0 para Windows x64](https://github.com/luccaOpro/poe2-overlay/releases/download/v0.17.0/PobOverlay-0.17.0.zip)** · Descomprimí todo el ZIP en una carpeta nueva y ejecutá PobOverlay.exe. Conservá las carpetas engine y link junto al ejecutable. Requiere Path of Building Community para PoE 2.

## Versión estable 0.17.0 · Objetos en español

Usá **Ctrl+C** o **Ctrl+Alt+C** para comparar objetos en español o inglés con tu personaje. La ficha conserva el nombre del juego y señala las propiedades que quedan fuera del cálculo.

[Notas de la versión](https://github.com/luccaOpro/poe2-overlay/releases/tag/v0.17.0)

## Versión anterior 0.16.0 · Asistente de compras

- **Market → Probar en PoB**. Activá No bajar resistencias para ocultar anuncios con pérdidas de resistencia efectiva o datos incompletos. El filtro es local, conserva la ranura solicitada y no protege el excedente sobre el máximo.
- **Comparados y Market → Ofertas**. Anotá precios y elegí Mayor mejora o Puntos por moneda. Las ofertas manuales se comparan en la moneda elegida. Con protección activa, el asistente, Ctrl+C, la ficha y la lupa priorizan la mejor posición sin pérdidas. Si ninguna cumple, se advierte y se desactiva la lupa. Los conjuntos se evalúan por su resultado combinado.
- **Recalcular** vuelve a medir los objetos pendientes con la build y los pesos actuales. Los precios manuales duran la sesión, hasta 50 objetos, y se eliminan al cambiar de personaje importado. Al fijar dos o tres piezas se muestran subtotales por moneda. Verificá el resultado conjunto en PoB.
- **Perfil**. La búsqueda por resistencia faltante estima el mínimo tras retirar la pieza en PoB. Revisá los filtros previos y confirmá el cambio con Ctrl+C.
- **Tasaciones**. Cuando faltan verificaciones obligatorias, la cotización queda como referencia de baja confianza y no se carga como precio observado en Crafting.
- **Sesión**. Sin lectura en vivo al reiniciar, la primera muestra nueva fija la referencia. La tasa necesita al menos un minuto entre lecturas. El registro reconoce «ha muerto.» y «has been slain.» del personaje activo.

## Guía rápida de la 0.15.1

### Probar anuncios con tu personaje

En **Market**, seleccioná el lugar exacto (por ejemplo, Anillo 2), activá Precio y vendedor si querés limitar el gasto y usá **Probar en PoB**. Se prueban hasta diez anuncios del mercado oficial con tu personaje cargado. La muestra toma los primeros anuncios por precio. En Por pesos, si no elegiste modificadores, la búsqueda anónima preselecciona por coincidencia entre hasta seis afijos que PoB considera importantes. La simulación local mantiene los pesos completos. El orden local permite comparar mejora por costo, puntos de PoB o precio. Solo las mejoras positivas con precio comparable se ordenan por rendimiento. Las monedas mixtas se comparan con cotizaciones recientes cuando están disponibles. Tocá un nombre para revisar los modificadores y verificá requisitos y resistencias antes de comprar. Los objetos sin identificar o que PoB no pueda comparar se omiten. Los efectos especiales pueden estar incompletos.

Cada tanda usa hasta dos consultas de comercio, guarda los resultados cinco minutos en memoria y deja al menos 15 segundos entre búsquedas nuevas. Respeta las pausas compartidas con Ctrl+C. **Ver anuncios** abre la búsqueda oficial y puede mostrar cambios de disponibilidad.

**Ctrl+C** muestra daño, supervivencia (EHP), movilidad efectiva y utilidad (cambios en la probabilidad de evitar estados). Las dos últimas se expresan en puntos porcentuales. El puntaje sigue usando tus pesos. El detalle corresponde al primer lugar de la comparación.

### Crafting

Copiá el equipo con **Ctrl+C** en el cliente en español o en inglés. La ficha junto al cursor conserva la comparación de PoB y el precio. Con precios activos puede sugerir guardar, probar una venta o aplicar un orbe sin abrir Crafting. Los avisos de competencia se basan en ofertas, no en ventas confirmadas. Ctrl+C usa solo la caché para los resultados de crafting. Para cotizar orbes usá **Comparar orbes** en Crafting. Las consultas manuales son limitadas y el tiempo de espera del mercado se conserva al reiniciar. Si hay afijos ambiguos o combinados, usá **Ctrl+Alt+C**. Después del paso volvé a copiar para confirmar el resultado.

La vista rápida compara la venta con un paso por orbe. Pondera tiers disjuntos de Craft of Exile. Los grupos usan la mediana de anuncios económicos de vendedores distintos. El porcentaje tasado mide la probabilidad cubierta por esos grupos. El resto usa la referencia de la rareza resultante con los afijos conservados o cero si falta. Una recomendación positiva exige cubrir el costo incluso tomando cero para el resto. Las ofertas pueden incluir afijos adicionales y no garantizan ventas. Las consultas se hacen por tandas para respetar los límites del mercado. Usá **Ampliar cobertura** para continuar.

- Se cubren transmutación, aumento, regal, exaltado y esencias compatibles de mágico a raro. Los tiers dependen de los datos locales de PoB. Los perfiles de prioridad son orientativos.
- Al elegir **Evaluar antes de gastar** con precios activos, se consultan los [pesos estimados de Craft of Exile](https://www.craftofexile.com/weightings?game=poe2) con caché local de 24 horas. Para un afijo y tier o mejor se divide el peso favorable por el total admisible. El primer cálculo supone reventa cero en fallos y usa anuncios de la liga. En la simulación detallada prevalece un porcentaje manual, después Craft of Exile y finalmente la muestra local si faltan pesos. Incluí los fallos. El intervalo de Wilson al 95% mide incertidumbre de la frecuencia para intentos independientes en condiciones equivalentes. No cubre sesgos, cambios de parche ni incertidumbre de los precios. Reiniciá con 0 y 0 si cambian las reglas.
- El margen esperado pondera las dos reventas tras la rebaja y resta el valor actual y el costo del paso. Cada pieza del lote se procesa una vez. Los anuncios son referencias. En Registro cargá costos y ventas efectivas para medir el ROI realizado.
- Oportunidades compara bases de nivel 80 y estima el mínimo de aciertos necesario si el fallo no se revende. El orden de escenarios usa el margen inferior cuando hay muestra y el valor supuesto en los demás.



Actualizar consulta el personaje sin escribir favoritos. Para guardar mejoras usá la estrella de Guía. Si falla la sesión, iniciá sesión en PoB e importá desde Import/Export.

- **Ctrl+C** en el juego en español o en inglés. Los objetos en español se traducen antes de pasarlos a Path of Building, que solo lee inglés. Por eso el detalle de PoB sigue en inglés. Si una propiedad no se puede traducir, la ficha avisa que no se cuenta. El overlay puede mostrarse en español o inglés. La ficha compara con tu personaje y muestra las ofertas cuando hay datos. Cada copia solicita como máximo una búsqueda oficial y una descarga de hasta diez anuncios. Los raros requieren dos coincidencias entre hasta cuatro afijos prioritarios. Los mágicos buscan el principal. El resto de los afijos se compara localmente y las coincidencias parciales se indican en la ficha. Las bases normales y el equipo único reconocido usan las propiedades visibles, incluidas defensas o DPS cuando se pueden leer.
- **Precio** basado en hasta diez ofertas económicas de compra inmediata. Se toma el mínimo de cada vendedor y se estima la mediana si hay tres vendedores o más. Se muestran las monedas por separado cuando no se conoce su equivalencia. Son precios pedidos y pueden variar. El mínimo sirve de referencia para una venta rápida. En mágicos y raros se contrasta el identificador y, cuando es inequívoco, el valor de cada afijo explícito con los anuncios. La ficha distingue los anuncios que cumplen el mínimo de los que verifican todo el grupo. Un valor ambiguo queda sin verificar. Para armas y armaduras también se filtra por DPS o por la defensa principal. Comparados conserva la consulta por liga, separada del precio ingresado a mano. Los resultados se reutilizan cinco minutos y se respetan las pausas del mercado. Ajustes permite desactivar los precios.
- **Piedras de mapa** con Ctrl+C. Ajustes permite editar las reglas de peligro, atención e interés por build. Separá frases con | y usá un umbral opcional, por ejemplo critical hit>=30. El umbral toma el valor anterior a la propiedad y señala casos ambiguos para revisión. En Perfil, Preparación para mapas calcula resistencias con la penalización final y abre Tienda con un mínimo orientativo por pieza. Solo suma bonos directos reconocibles. Confirmá el reemplazo en PoB. Revisá siempre los modificadores del juego.
- **Sesión** está debajo de las resistencias en Perfil. Tocá la barra para desplegarla o usá el acceso lateral de Sesión. Al cerrarla, el cronómetro sigue funcionando. El contador lateral y Sesión registran el tiempo en mapas con el juego en primer plano desde que se detecta la zona. Volver al mismo mapa por portal no suma otro. XP/h usa el tiempo entre importaciones del mismo personaje separadas por un minuto o más, incluidas las pausas. Los datos de sesión quedan en memoria. El tiempo hasta el próximo nivel es una proyección con la tasa actual. Desde Ajustes podés activar la lectura aproximada de XP en vivo. Solo examina la franja inferior de experiencia mientras el juego está en primer plano, sin guardar imágenes. Si no reconoce la barra usa la última importación. Los avisos de nivel del personaje en Client.txt permiten volver a medir después de subir.
- **Perfil** permite copiar patrones de búsqueda para pegar en el alijo. Los ejemplos usan los nombres del cliente en inglés. Podés guardar varios patrones con nombre y recuperar o eliminar cada uno. Si hay próximas gemas en la guía, aparecen agrupadas para buscarlas.

El retrato abre Perfil. Arrastrá las solapas o usá la rueda para recorrerlas. Mayús + arrastrar cambia el orden. En Ajustes se elige Español o English. En Tienda activá cada grupo para incluir sus filtros. Buscar abre la web, el disquete guarda en Biblioteca, **★ PoE** agrega y verifica un favorito del juego y la escoba borra TODOS los favoritos del juego con confirmación y respaldo. La flecha circular envía /exit y puede enviar Enter después de cuatro segundos. Desactivá esa opción en Ajustes si preferís elegir el personaje a mano.

Path of Building encima de Path of Exile 2: copiás un item en el juego y ves al instante cuánto cambia tu personaje.

- **Comparar:** mouse sobre el item y Ctrl+C. Aparece un puntaje para tu personaje (0 es igual que ahora, más alto es mejor) y el mismo detalle que muestra Path of Building. El puntaje usa los pesos que elegís en Tienda. Se cierra al mover el mouse.
- **Personaje:** se toma de la última importación hecha en Path of Building, sin guardar la build. **Actualizar** la pide sin salir del juego: la hace tu propio Path of Building, con la sesión que ya tiene, así que la app no la lee ni se conecta a GGG. Si lo abrís desde la app puede quedar abierto y tarda un instante; si está cerrado, se abre sin ventana y se cierra solo (unos 15 segundos); si lo abriste por tu cuenta o no toma el pedido, el overlay intenta importar en segundo plano sin cerrar tu ventana. La sesión debe estar vigente.
- **Actualización automática:** cada 10 minutos con PoE 2 en primer plano, el panel cerrado y el personaje importado seleccionado. En Ajustes podés elegir Manual, 5, 10 o 20 minutos. Se usa el último personaje importado en PoB, aunque estés jugando con otro. No se reescriben favoritos automáticamente. Si el acceso vence, importá en PoB y pulsá Actualizar para reanudar.
- **Conexión:** el encabezado muestra si PoB responde. Una ventana abierta desde una versión anterior puede indicar «sin enlace» hasta que vuelvas a abrirla desde el overlay. Si no toma el pedido se usa una instancia temporal, sin cerrar tu ventana.
- **Solapa:** siempre visible en el borde de la pantalla. Un clic despliega el panel (también Alt+B); en Ajustes podés elegir los accesos directos que se muestran bajo el nivel. Manteniendo apretado se mueve a lo largo del borde o al otro lado.
- **Habilidades:** elegís una o varias y el daño se calcula con la suma.
- **Prioridades de equipo:** en Tienda, Analizar compara el peso de hasta tres propiedades explícitas típicas con el mínimo de búsqueda de PoB para cada lugar. Es una estimación relativa. Las propiedades pueden ser incompatibles entre sí o requerir un nivel superior. La lupa abre Mejoras con tus pesos y filtros de precio.
- **Presupuesto:** copiá objetos y anotá precio y moneda en Comparados. En Tienda, Mis ofertas muestra las tres mejoras mejor puntuadas que no superen tu tope. Usa los objetos que mediste con los pesos actuales. No consulta listados ni convierte monedas. Los precios anotados duran lo mismo que la comparación.
- **Conjuntos:** fijá dos o tres piezas en Comparados para probarlas juntas en PoB. Las resistencias muestran los límites del personaje.
- **Guardadas:** el disquete guarda la consulta localmente entre sesiones. En Favoritos del juego podés quitar una búsqueda individual con confirmación y respaldo.
- **Tienda:** buscás un item exacto, parecidos a uno o mejoras para tu personaje con el peso que le des a cada estadística. Podés pedir propiedades que tiene que tener o que no puede tener, y se abre la búsqueda oficial.
- **Consejos:** qué runas, propiedades y soportes le suman más a tu personaje, calculado con Path of Building.
- **Precios:** moneda, runas, gemas y únicos de tu liga, de [poe.ninja](https://poe.ninja), en una lista. Ctrl+C prioriza el mercado oficial para equipo único reconocido. Se pueden apagar en Ajustes.
- **Filtro de loot:** en Ajustes, arma un filtro aparte que resalta lo que pide tu guía y lo valioso, sobre el filtro que ya uses.
- **Guía:** lee los archivos `.build` del planificador del juego: qué pasivas siguen, qué gemas faltan y un botón para buscar cada pieza en la tienda.
- **Market del juego:** pasa las piezas de la guía a tus búsquedas favoritas del market, ordenadas por cuánto le suman a tu personaje. También las búsquedas de la Tienda, con los pesos y su suma. Aparecen al volver a entrar con el personaje.
- **Iconos:** de items y habilidades, bajados una sola vez de [RePoE](https://github.com/repoe-fork/repoe-fork). Se pueden apagar en Ajustes.
- **Actualizaciones:** la app busca versiones nuevas sola o desde Ajustes, y las instala cuando aceptás o al cerrarla. Después te muestra las novedades una vez; quedan en Ajustes.

Los cálculos los hace el motor de [Path of Building Community](https://github.com/PathOfBuildingCommunity/PathOfBuilding-PoE2), que tiene que estar instalado. La app no modifica esa instalación.

## Market · vista previa 0.8.0-2

**Buscar** abre la búsqueda en el navegador y la guarda en Recientes durante la sesión del overlay. No crea favoritos en tu cuenta web.

**La estrella** escribe en LocalSave. Guardá todas las búsquedas antes de abrir el market. Si ya lo abriste, usá Recargar Market y comprobá la selección de personaje.

En una prueba local del 14/12/2026 el primer panel mostró el favorito A. Tras agregar B, reabrir el panel y cambiar de zona no mostraron B. Reemplazar el contenido de A conservando el nombre tampoco cambió lo que cargaba al seleccionarlo. No se confirmó un mecanismo nativo de recarga en caliente ni se midió un intervalo de actualización.

## Vista previa 0.8.0

- En **Ajustes** podés elegir **Resumen** o **Detalle de PoB** para Ctrl+C. Ambos usan el puntaje con los pesos de Tienda. El panel compacto de Personaje se activa por separado.
- En **Comparados**, fijá dos objetos distintos y elegí **Probar juntas**. La selección es temporal. PoB calcula ambos reemplazos juntos.
- En **Personaje**, elegí una resistencia y una ranura para preparar una búsqueda con un mínimo editable. La referencia es 75 %. Comprobá el resultado real con Ctrl+C antes de comprar, porque la pieza equipada puede aportar resistencias. Progresión resume la guía seleccionada.
- En **Tienda**, elegí moneda y presupuesto. **Recientes** permite abrir en la web las últimas búsquedas pasadas al market en esta sesión. Al cambiar los datos de la build se limpia la lista. Guardar en disco no confirma que el juego haya releído los favoritos. Si ya abriste el market, podés usar la web o volver a entrar al personaje.
- Para verificar el protocolo sin PoB ni red, ejecutá el proyecto tests/link en Windows. Simula el proceso conectado y la instancia auxiliar con datos ficticios.

## Instalar

1. Instalá [Path of Building Community para PoE2](https://github.com/PathOfBuildingCommunity/PathOfBuilding-PoE2/releases) e importá tu personaje en Import/Export.
2. Bajá `PobOverlay-X.Y.Z.zip` de la [última versión](https://github.com/luccaOpro/poe2-overlay/releases/latest).
3. Descomprimilo en una carpeta tuya, por ejemplo Documentos, y abrí `PobOverlay.exe`.

Windows puede avisar que no conoce el programa, porque no está firmado. El juego tiene que estar en ventana sin bordes.

## Qué hace y qué no con el juego

Lee el portapapeles al pulsar Ctrl+C con el juego activo. **Recargar Market** envía /exit una vez por clic. Tras cuatro segundos sin intervención y con el juego en primer plano intenta confirmar con Enter si está activado en Ajustes. No detecta la pantalla de selección. No lee la memoria del juego. Puede crear el filtro PoB Overlay.filter y favoritos en LocalSave. Al guardar protege los favoritos manuales. La papelera permite borrar todos con confirmación, incluidos los manuales. Antes guarda una copia en %USERPROFILE%\.pob-overlay\market-backups. Para restaurarla, con el juego cerrado, copiá el contenido del respaldo elegido a LocalSave, incluida la carpeta .pob-overlay. Respaldá los archivos actuales antes de reemplazarlos.

La aplicación consulta GitHub, el servicio de iconos y poe.ninja. Si activás los precios, Ctrl+C puede enviar al mercado oficial de PoE 2 la liga, base, rareza y filtros de atributos de equipo. No usa credenciales para cotizar. El servicio de búsqueda de mercado puede cambiar o limitar solicitudes. El cronómetro lee localmente eventos de cambio de zona de logs/Client.txt. Se puede desactivar en Ajustes. Los registros de juego no se envían a servicios externos.

## Si Ctrl+C no hace nada

- **Idioma del juego.** Los objetos se pueden copiar en español o en inglés. En otros idiomas la app avisa que no los puede leer.
- **Personaje.** Para ver la comparación, importá tu personaje en Path of Building, en Import/Export.
- **Pantalla.** Usá el juego en ventana sin bordes. En pantalla completa exclusiva el overlay puede quedar tapado.
- **Portapapeles.** Si otro programa lo bloquea, la app lo avisa.

El motivo queda anotado en `%USERPROFILE%\.pob-overlay\log.txt`.

## Compilar

Con el SDK de .NET 10:

```
dotnet build src -c Release -o dist/app
```

El programa queda en `dist/app/PobOverlay.exe`.

## Probar

```
node tests/engine.js "ruta/a/una/build.xml o personaje.json" "ruta/a/una/guia.build"
dotnet run --project tests/layout -c Release
powershell -STA -File tests/live.ps1 -ItemFile "ruta/a/un/item.txt"
```

## Estructura

- `src/engine`: órdenes en Lua que corren sobre PoB, en un proceso aparte.
- `src`: ventana en C# y WPF.
- `tools/passives.js`: rehace la tabla de pasivas de la guía cuando PoB cambia de árbol.
- `tools/icon.ps1`: dibuja el icono del programa.
- `tools/icons.js`: rehace la tabla de iconos cuando sale un parche.
- `tools/spanish.js`: rehace la tabla de textos en español (`src/es.tsv`) cuando sale un parche.

This product isn't affiliated with or endorsed by Grinding Gear Games in any way.

`src/engine/simplegraphic_stubs.lua` viene de Path of Building Community, con licencia MIT.
