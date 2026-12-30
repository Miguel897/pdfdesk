# PdfDesk

[English](README.md) · **Español**

Una aplicación de Windows pequeña y rápida para las tareas habituales con PDF: ver, buscar, reordenar, combinar, anotar, rellenar formularios y firmar.
Nada sale de tu PC y nada se escribe hasta que pulsas **Guardar**.

[![CI](https://github.com/Miguel897/pdfdesk/actions/workflows/ci.yml/badge.svg)](https://github.com/Miguel897/pdfdesk/actions/workflows/ci.yml)
[![Última versión](https://img.shields.io/github/v/release/Miguel897/pdfdesk?label=versi%C3%B3n)](https://github.com/Miguel897/pdfdesk/releases/latest)
[![Licencia: uso gratuito](https://img.shields.io/badge/licencia-uso%20gratuito-blue)](LICENSE)
[![Hoja de ruta](https://img.shields.io/badge/hoja%20de%20ruta-GitHub%20Project-blue)](https://github.com/users/Miguel897/projects/2)

![PdfDesk mostrando un informe con las miniaturas de sus páginas](docs/images/es/viewer.png)

- **Ver** PDF con desplazamiento continuo y fluido, zoom y miniaturas; **buscar texto** (Ctrl+F); saltar por los **marcadores** y seguir **enlaces**.
- **Reordenar** páginas arrastrando las miniaturas (selección múltiple con Ctrl/Mayús), **girarlas**, **duplicarlas** y **eliminarlas**, con deshacer y rehacer.
- **Combinar** los PDF e imágenes de una carpeta: marca archivos, ordénalos por nombre (`2` antes que `10`), por fecha o a mano, y ajusta el resultado página a página antes de guardar.
- **Insertar** páginas de otros PDF o **imágenes** (JPG, PNG…: una página cada una, sin recomprimir las fotos) soltando archivos sobre las miniaturas, o insertar una **página en blanco**.
- **Extraer** las páginas seleccionadas a un PDF nuevo, **dividir** un documento en un PDF por página o **exportar páginas como imágenes PNG/JPG** (menú ⋯).
- **Numerar páginas** («Página 1 de 12», en cualquier esquina) y editar las **propiedades del documento** (título, autor…).
- **Rellenar formularios**:
  - **Texto** escribe el texto en la propia página (se ve igual en cualquier visor).
  - **Texto editable** lo guarda como una anotación estándar que Acrobat, Edge, etc. pueden mover y editar.
  - **Imagen** coloca una imagen en la página, por ejemplo una firma escaneada (los PNG transparentes siguen siéndolo); arrastra para moverla, o su esquina para cambiar el tamaño.
  - PDF rellenables: los campos de texto y las casillas se destacan y se pueden rellenar o marcar. Si quieres, se **acoplan** al guardar para que no se puedan cambiar.
- **Seleccionar y copiar** texto, **resaltarlo**, **subrayarlo** o **tacharlo**, y añadir **notas**; una pestaña lista todas las anotaciones.
- **Dibujar** con el lápiz (o firmar a mano), rectángulos y flechas. Las marcas son anotaciones PDF estándar y se pueden volver a editar al reabrir el archivo.
- **Imprimir** todas las páginas, las seleccionadas o un intervalo (Ctrl+P), incluidos los cambios sin guardar.
- En **español e inglés** (según Windows, o en ⋯ › Idioma), con tema **claro y oscuro**.
- Abre PDF protegidos con contraseña (la pide al abrirlos).

| Rellenar formularios | Combinar los PDF de una carpeta |
|---|---|
| ![Rellenando los campos de un formulario](docs/images/es/forms.png) | ![La ventana Combinar con los PDF de una carpeta](docs/images/es/combine.png) |
| **Resaltar, dibujar y añadir notas** | **Buscar texto y saltar por los marcadores** |
| ![Resaltados, un rectángulo, una flecha y una nota en una página, con la pestaña de anotaciones abierta](docs/images/es/annotations.png) | ![Resultados de una búsqueda resaltados en la página, con la pestaña de marcadores abierta](docs/images/es/find.png) |
| **Firmar con una imagen de tu firma** | **Tema oscuro** |
| ![Una firma escaneada sobre la línea de firma de un documento](docs/images/es/signature.png) | ![PdfDesk con el tema oscuro](docs/images/es/dark.png) |

Las capturas usan documentos de ejemplo ficticios.

## Descarga

Descarga `PdfDesk.exe` de la [última versión](https://github.com/Miguel897/pdfdesk/releases/latest).
Es un único archivo autónomo: sin instalador, sin instalar .NET y sin permisos de administrador.
De uso gratuito, también en empresas ([licencia](#licencia)).

Requisitos: Windows 10/11 x64.

El exe no está firmado digitalmente, así que SmartScreen puede avisar la primera vez (**Más información › Ejecutar de todas formas**).

### Verificar la descarga

Cada versión incluye la suma SHA-256 en `SHA256SUMS.txt`. En PowerShell, en la carpeta de descargas:

```powershell
(Get-FileHash .\PdfDesk.exe -Algorithm SHA256).Hash.ToLower()
```

El resultado debe coincidir con el valor de `SHA256SUMS.txt`. Las versiones llevan además una atestación de
procedencia de GitHub, que demuestra que el exe lo generó el flujo de publicación de este repositorio a partir
del código etiquetado. Con [GitHub CLI](https://cli.github.com/):

```powershell
gh attestation verify .\PdfDesk.exe --repo Miguel897/pdfdesk
```

### Abrir PDF desde el Explorador

En PdfDesk: **⋯ › Mostrar PdfDesk en «Abrir con»**. Después, en el Explorador, haz clic derecho en un PDF ›
**Abrir con › Elegir otra aplicación › PdfDesk** y elige **Siempre** si quieres que sea la predeterminada.
Se registra solo para tu usuario (sin administrador). Si mueves `PdfDesk.exe`, vuelve a usar esa opción del menú.

## Cómo se usa

| Acción | Cómo |
|---|---|
| Abrir | Ctrl+O, soltar un PDF en la ventana o «Abrir con» del Explorador |
| Guardar / Guardar una copia | Ctrl+S / Ctrl+Mayús+S (un documento combinado pide nombre la primera vez) |
| Imprimir | Ctrl+P |
| Seleccionar texto | Arrastrar, doble clic (palabra), triple clic (línea), Ctrl+A; Ctrl+C copia |
| Marcar el texto seleccionado | H resaltar, U subrayar, K tachar |
| Resaltador / lápiz | H / P |
| Pegar una imagen | Ctrl+V |
| Deshacer / Rehacer | Ctrl+Z / Ctrl+Y |
| Mover páginas | Arrastrar las miniaturas, o Alt+↑ / Alt+↓ |
| Girar / duplicar / eliminar páginas | Botones de la barra, Ctrl+D, Supr o clic derecho en una miniatura (páginas seleccionadas o la actual) |
| Añadir páginas de otros PDF | Soltar archivos sobre las miniaturas en la posición deseada, o sobre la página para añadirlos al final |
| Herramienta de texto / de texto editable | T / Mayús+T; después, clic en una página y escribir. Esc termina |
| Mover un cuadro de texto | Arrastrar el tirador azul de su izquierda |
| Navegar | RePág / AvPág, Inicio / Fin, o escribir un número de página en la barra de estado |
| Zoom | Ctrl+rueda, Ctrl+más / Ctrl+menos, Ctrl+0; ajustar al ancho o a la página en la barra de estado |
| Todos los atajos | F1, o ⋯ › Atajos de teclado |

Conviene saber:

- Al guardar se escribe primero un archivo temporal que después sustituye al original, así que un error al guardar nunca daña el archivo.
- Un documento que viene de un solo archivo conserva sus campos de formulario, marcadores y metadatos. Uno
  combinado se monta página a página: los valores rellenados siguen visibles, pero los campos dejan de ser
  interactivos y se pierden los marcadores.
- Las copias guardadas de un PDF protegido no llevan contraseña.
- El **texto editable**, las marcas y los dibujos se pueden volver a editar al reabrir el archivo, salvo que
  otro programa los haya cambiado. El **texto** normal pasa a formar parte de la página: solo se puede editar
  hasta que cierras el documento.

## Privacidad

PdfDesk funciona sin conexión. No tiene telemetría, no se conecta a la red y no necesita cuenta. Tus
archivos nunca salen de tu PC. Lo único que escribe, además de tus PDF, es lo siguiente.

## Dónde se guardan los datos

| Qué | Dónde |
|---|---|
| Ajustes (ventana, archivos recientes, texto) | `%APPDATA%\PdfDesk\settings.json` |
| Registro de errores (7 días) | `%LOCALAPPDATA%\PdfDesk\logs` (⋯ › Abrir la carpeta de registros) |
| Registro de «Abrir con» | `HKCU\Software\Classes\PdfDesk.pdf`, `HKCU\Software\Classes\Applications\PdfDesk.exe` |

## Desarrollo

El código se publica para que cualquiera pueda revisarlo; la [licencia](#licencia) no permite modificarlo ni
reutilizarlo.

La compilación, la publicación de versiones y la estructura del proyecto se describen en el
[README en inglés](README.md#build).

## Licencia

PdfDesk es de uso gratuito, también **con fines comerciales en empresas**, pero no es código abierto: el
código se puede leer, pero no modificar, reutilizar en otros proyectos ni redistribuir. Los términos exactos
están en [LICENSE](LICENSE) (en inglés). Las versiones hasta la 0.6.0 se publicaron con licencia MIT y la conservan.

PdfDesk.exe incluye PDFium, CommunityToolkit.Mvvm y el entorno de ejecución de .NET. Sus licencias están en
[THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt) y también en la aplicación, en **⋯ › Acerca de PdfDesk**.
