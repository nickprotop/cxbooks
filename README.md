# cxbooks

<div align="center">

[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![.NET](https://img.shields.io/badge/.NET-10.0-purple.svg)](https://dotnet.microsoft.com/)

</div>

**Search your own books and documents from the terminal, and see where in each book the words are.**

Point cxbooks at your folders. It reads every PDF, EPUB, Word document, web page and text file in them, and
from then on a word takes milliseconds: which books have it, on which pages, and the page itself with the word
lit. You can search while it is still reading.

![Search: where in each book the word is](docs/images/search.png)

## Four screens

- **Search.** One bar for each book, from its first page to its last, so a chapter about your subject stands out
  as a peak. The page at the peak is open at the right.
- **Map.** All the books on a plane, alike ones near each other. cxbooks compares the words of every two books and
  names each region by the words its books share. Type, and the books that have the word light up.
- **X-ray.** One book from end to end: the people of a novel, or the chapters of a textbook by their main word, and
  the pages they are on. Every word you type gets a line of its own, and below it the words that go together
  with it in that book. The book stays while you type; `Esc` with nothing typed lets it go,
  and then the book comes that is most about the word. `PgUp` and `PgDn` show the covers around it.
- **Library.** The covers, and how the reading is going.

| Map | X-ray |
|---|---|
| ![Map: alike books near each other](docs/images/map.png) | ![X-ray: the people of Dracula](docs/images/xray.png) |

![Library: the covers](docs/images/library.png)

The books in the pictures are from [Project Gutenberg](https://www.gutenberg.org).

## Quick start

**Linux and macOS:**
```bash
curl -fsSL https://raw.githubusercontent.com/nickprotop/cxbooks/master/install.sh | bash
```

**Windows (PowerShell):**
```powershell
irm https://raw.githubusercontent.com/nickprotop/cxbooks/master/install.ps1 | iex
```

PDFs also need `pdftotext` and `pdftoppm` from poppler: `sudo apt install poppler-utils`, `brew install poppler`, or on
Windows poppler with its `bin` folder on the PATH. The other kinds of file need nothing else.

**From source**, with the .NET 10 SDK:
```bash
git clone https://github.com/nickprotop/cxbooks.git
cd cxbooks
./build-and-install.sh
cxbooks
```

The first start asks for a folder. `cxbooks status epilepticus` starts with a search.

## Keys

| Key | Does |
|---|---|
| any letter | searches; several words find the pages that have all of them |
| `Tab`, `Shift+Tab` | next and previous screen |
| arrows, `Home`, `End` | book and page; on the map, the closest book in that direction |
| `Enter` | X-ray of the book, and back |
| `PgUp`, `PgDn` | scroll; zoom on the map; other book in the X-ray |
| `Shift`+arrows, `Alt`+`W` `A` `S` `D` | move the map; `Home` shows all of it |
| `F2` | related words, subjects or names, in the X-ray |
| `Esc`, `Ctrl+U` | clear the search; `Esc` once more in the X-ray lets the book go |
| `Ctrl+O` | options: folders, search, reading, converters |
| `Ctrl+Q` | quit |

The tabs, the results, the map and the covers can be clicked, and a double click on a result or a cover opens its
X-ray. The wheel scrolls the results, the covers, and the page that is open. The map moves when you drag it, and
the wheel or a double click zooms; from near, the books have their titles.

## Good to know

- **Your files are only read, never changed.** The library is in `~/.local/share/cxbooks` (on Windows `%LOCALAPPDATA%\cxbooks`): the text, small covers
  and the index. Delete that folder to start again.
- **Scans have no text**, so they are counted but not searched. Run them through OCR first, for example with
  `ocrmypdf`.
- **Accents and capitals never matter**: `θάλασσα` finds `ΘΑΛΑΣΣΑ`. A search means the beginning of a word, so
  `depress` finds *depression*; the options can change it to whole words.
- Text, web pages, EPUB and Word files have no fixed pages. cxbooks cuts them into pages of about 1,800 letters.

## Built with

- [LeanCorpus](https://github.com/jordansrowles/LeanCorpus), the full-text search engine. Each page is one
  document in its index, and it answers every search.
- [SharpConsoleUI](https://github.com/nickprotop/ConsoleEx), the terminal interface.

## Development

```bash
dotnet test
```

The tests use the whole app without a terminal, with real keys and clicks, on small invented books. To look at the
app the same way, start it with `--headless` and ask it with
[`cxdbg`](https://nickprotop.github.io/ConsoleEx/docs/CXDBG.html).

## License

MIT
