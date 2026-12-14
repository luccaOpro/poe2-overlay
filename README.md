# PoB Overlay

Path of Building encima de Path of Exile 2: copiás un item en el juego y ves al instante cuánto cambia tu personaje.

- **Comparar:** mouse sobre el item y Ctrl+C. Aparece un puntaje para tu personaje (0 es igual que ahora, más alto es mejor) y el mismo detalle que muestra Path of Building. El puntaje usa los pesos que elegís en Tienda. Se cierra al mover el mouse.
- **Personaje:** se toma de la última importación hecha en Path of Building, sin guardar la build. **Actualizar** la pide sin salir del juego: la hace tu propio Path of Building, con la sesión que ya tiene, así que la app no la lee ni se conecta a GGG. Si lo abrís desde la app puede quedar abierto y tarda un instante; si está cerrado, se abre sin ventana y se cierra solo (unos 15 segundos); si lo abriste por tu cuenta, el mismo botón lo cierra, lo vuelve a abrir conectado y sigue.
- **Solapa:** siempre visible en el borde de la pantalla. Un clic despliega el panel (también Alt+B); manteniendo apretado se mueve a lo largo del borde o al otro lado.
- **Habilidades:** elegís una o varias y el daño se calcula con la suma.
- **Tienda:** buscás un item exacto, parecidos a uno o mejoras para tu personaje con el peso que le des a cada estadística. Podés pedir propiedades que tiene que tener o que no puede tener, y se abre la búsqueda oficial.
- **Consejos:** qué runas, propiedades y soportes le suman más a tu personaje, calculado con Path of Building.
- **Precios:** moneda, runas, gemas y únicos de tu liga, de [poe.ninja](https://poe.ninja), en una lista y al hacer Ctrl+C. Se pueden apagar en Ajustes.
- **Filtro de loot:** arma un filtro aparte que resalta lo que pide tu guía y lo valioso, sobre el filtro que ya uses.
- **Guía:** lee los archivos `.build` del planificador del juego: qué pasivas siguen, qué gemas faltan y un botón para buscar cada pieza en la tienda.
- **Market del juego:** pasa las piezas de la guía a tus búsquedas favoritas del market, ordenadas por cuánto le suman a tu personaje. También las búsquedas de la Tienda, con los pesos y su suma. Aparecen al volver a entrar con el personaje.
- **Iconos:** de items y habilidades, bajados una sola vez de [RePoE](https://github.com/repoe-fork/repoe-fork). Se pueden apagar en Ajustes.
- **Actualizaciones:** la app busca versiones nuevas sola o desde Ajustes, y las instala cuando aceptás o al cerrarla. Después te muestra las novedades una vez; quedan en Ajustes.

Los cálculos los hace el motor de [Path of Building Community](https://github.com/PathOfBuildingCommunity/PathOfBuilding-PoE2), que tiene que estar instalado. La app no modifica esa instalación.

## Instalar

1. Instalá [Path of Building Community para PoE2](https://github.com/PathOfBuildingCommunity/PathOfBuilding-PoE2/releases) e importá tu personaje en Import/Export.
2. Bajá `PobOverlay-X.Y.Z.zip` de la [última versión](https://github.com/luccaOpro/poe2-overlay/releases/latest).
3. Descomprimilo en una carpeta tuya, por ejemplo Documentos, y abrí `PobOverlay.exe`.

Windows puede avisar que no conoce el programa, porque no está firmado. El juego tiene que estar en ventana sin bordes.

## Qué hace y qué no con el juego

Lee el portapapeles cuando el jugador aprieta Ctrl+C con el juego adelante. Escribe en el juego una sola cosa, y solo cuando apretás "Recargar market": `/exit` en el chat, una vez por clic. No lee la memoria del juego y no cambia archivos tuyos. Solo si lo pedís, crea los suyos: `PoB Overlay.filter` en la carpeta de filtros y favoritos del market que empiezan con "PoB ".

A la red sale para buscar versiones nuevas en GitHub, bajar los iconos y consultar precios en poe.ninja. No manda datos tuyos. Las búsquedas van al market del juego o, si preferís, se abren en el navegador.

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

This product isn't affiliated with or endorsed by Grinding Gear Games in any way.

`src/engine/simplegraphic_stubs.lua` viene de Path of Building Community, con licencia MIT.
