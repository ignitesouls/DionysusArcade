# French texts of Ignite 2v2

A list's French version is next to it, with `.fr` in its name. A text without one shows in English, so a list can be half done. The game takes the French texts by itself when it is set to French; the launcher goes by the language of Windows.

| File | What it holds | Where it shows |
|---|---|---|
| `text.csv` | messages, weapon names and effects | in game |
| `text_replace.csv` | words to replace everywhere. In the French file, `From` has to be the game's own French word | in game |
| `boss_names.csv` | names for bosses that have none | boss health bars |
| `loading_tips.csv` | our loading screen tips | loading screens |
| `featured_classes.csv` | the lines `Name (fr)` and `Description (fr)`, in the file itself. Without a description, the class shows its equipment with the game's French names | class selection |
| `../../me3-v0.8.0/bin/prepare-save.csv` | the launcher's questions about save files | before the game starts |

Starting classes of normal seeds need nothing: their equipment is listed with the game's French names.

## With eldentrans

https://github.com/ignitesouls/eldentrans. In a folder of your own, with `$D` as Dionysus' `Resources` folder and `$G` as the folder of an unpacked game:

```powershell
$S = "$D\PatchSets\ignite_2v2"
eldentrans build-glossary --pair "$G\msg\engus" "$G\msg\frafr"   # once: the game's own French names
eldentrans scan "$S\text.csv" "$S\text_replace.csv" "$S\boss_names.csv" "$S\loading_tips.csv" "$D\me3-v0.8.0\bin\prepare-save.csv" --csv-columns Value,Name,From,To,Title,Text
# fill in the french column of review.csv
eldentrans check --review review.csv
eldentrans apply --review review.csv --beside
```

After new English text, run `scan` again in the same folder: it keeps what is filled in and adds the new rows. The French class names and descriptions go into `featured_classes.csv` by hand.

Keep `{0}`, `{1:d}` and `\n` in the French as they are in the English. Without `--csv-columns`, the words From and To at the top of `text_replace.csv` count as text to translate, which would break the file.
