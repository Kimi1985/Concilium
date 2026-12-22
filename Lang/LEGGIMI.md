# Aggiungere o correggere una lingua

Ogni lingua è un file `Lang/<codice>.json` (UTF-8) incorporato nel programma (`<EmbeddedResource Include="Lang\*.json" />` nel `.csproj`).
Un nuovo file compare da solo nell'elenco «Lingua» dei Settaggi: nessun altro punto del codice cambia.

```json
{
 "meta": { "code": "fr", "name": "Français", "plural": "zero-one", "rtl": false, "font": "Segoe UI", "order": 40 },
 "strings": {
  "Condividi schermo…": "Partager l'écran…",
  "{0} persona": { "one": "{0} personne", "other": "{0} personnes" },
  "annulla l'ultimo tratto::Annulla": "Annuler"
 }
}
```
- Chiave = testo originale in italiano; con contesto: `contesto::testo`.
- `plural`: `none` (ja, zh, id) · `one-other` (it, en, es, pt-PT) · `zero-one` (fr, pt-BR, hi) · `ru` · `ar`. Le voci a plurale sono oggetti con le forme CLDR (zero, one, two, few, many, other).
- `rtl`: true per le lingue da destra a sinistra (l'interfaccia viene specchiata).
- `font`: elenco `A|B|C` di caratteri di Windows da provare (es. `Yu Gothic UI|Meiryo UI|Segoe UI`).
- `order`: posizione nell'elenco.
- Voci mancanti → inglese → italiano. Segnaposto `{0}`, `{1}` invariati; spazi iniziali/finali e a capo come nell'originale.
- Controllo automatico (strumenti nel repository di lavoro): `validate.py <codice>` verifica completezza, segnaposto, plurali, riferimenti tra voci.
