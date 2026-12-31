# Výměnný JSON Mastermindu, verze 2

Veřejný formát pro přenos obsahu map mezi Mastermindem a jinými programy. Není to vnitřní `map.json` ze souboru `.mmind`; úplnou kopií mapy zůstává `.mmind`. Zápis i čtení jsou v [ExchangeJson.cs](../src/Modules/Mastermind/ExchangeJson.cs).

## Příklad

```json
{
  "format": "radimnexus-mastermind",
  "version": 2,
  "sheets": [
    {
      "id": "s1",
      "name": "Plán",
      "structure": "mind",
      "topics": [
        {
          "id": "t1",
          "text": "Chata",
          "note": "Rozpočet do jara",
          "children": [
            {
              "id": "t2",
              "text": "Střecha",
              "subtitle": "do května",
              "status": "Rozpracováno",
              "progress": 40,
              "priority": 2,
              "done": false,
              "tags": [{ "name": "důležité", "color": "#D97706" }],
              "fields": [{ "name": "Cena", "type": "number", "value": "1200" }],
              "icon": "prio-star",
              "link": "https://example.com/"
            },
            { "id": "t3", "text": "Zahrada", "target": { "sheet": "s2", "label": "podrobnosti" } }
          ]
        },
        { "text": "Volné téma" }
      ],
      "relations": [{ "from": "t2", "to": "t3", "label": "potom", "arrows": "end" }]
    },
    { "id": "s2", "name": "Zahrada", "topics": [{ "text": "Zahrada" }] }
  ]
}
```

## Pravidla

- Kódování UTF-8, nejvýš 16 MiB, 10 000 témat na list a 256 úrovní.
- Povinné jsou `format`, `version`, `sheets`, u listu `name` a `topics`, u tématu `text`, u štítku `name`, u vlastního pole `name`, `type` a `value`, u vztahu `from` a `to`. Ostatní lze vynechat.
- Neznámá nebo opakovaná položka, jiná verze a špatný typ znamenají odmítnutí celého souboru.
- `id` je libovolný text jedinečný v souboru, zvlášť pro témata a pro listy. Slouží jen pro `relations` a `target`; mapa po načtení dostane vlastní identity.
- První položka v `topics` je hlavní téma, další jsou volná témata. Pořadí `children` je pořadí v mapě.

| Položka | Hodnoty |
|---|---|
| `structure` (list, i téma pro větev) | `mind`, `tree`, `organization`, `free`, `timeline`, `ishikawa`, `radial`, `process`, `matrix`, `cycle`, `network` |
| `direction` (list, v2) | `topDown`, `leftRight` (pro `process`) |
| `axisLabels` (list, v2) | pole přesně 4 textů do 80 znaků pro popisky os matice |
| `incomingLabel` (téma, v2) | popisek vstupní šipky kroku (např. `Ano`, `Ne`) |
| `route` (vztah, v2) | `curve`, `straight`, `orthogonal` |
| `startSide`, `endSide` (vztah, v2) | `auto`, `top`, `right`, `bottom`, `left` |
| `view` | `standard`, `compact`, `expanded` |
| `progress`, `priority` | 0 až 100; 1 až 5 |
| `done` | `true`, `false`; bez položky nemá téma zaškrtávátko |
| `collapsed` | `true` pro sbalenou větev |
| `fields[].type` | `text`, `number`, `date`, `boolean`; `value` je vždy text |
| `icon` | ID ikony z galerie, např. `prio-star`; neznámé se vynechá s upozorněním |
| `symbol` | `star`, `flag`, `idea`, `heart`, `question`, `warning` (starší značka) |
| `link` | jen adresa `http` nebo `https`, jiná se vynechá s upozorněním |
| `target` | právě jedno z `topic` a `sheet`, volitelně `label` |
| `arrows` | `none`, `start`, `end`, `both` |

Nepřenáší se barvy a písma, ruční rozmístění, ohraničení, souhrny, komentáře, obrázky, přílohy, vlastní ikony ani formátování poznámek.
