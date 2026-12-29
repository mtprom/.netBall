# Player portraits

The comparison page shows a newsprint portrait when a player has one, and a jersey with their name, number and team color from the database when they don't. Team color is applied by the page, so a trade needs no new picture.

A portrait is two things, both written by `portraits.py`: `src/assets/portraits/<player id>.webp` and the credit for it in `src/data/portraits.json`.

## Set up once

Python 3.13 and about 180 MB for two models, which download on first use into `models/` (not committed).

    pip install -r tools/portraits/requirements.txt

## Add or replace a photo

The photo folder holds `manifest.json` (credit, license and source for each player), `wide/<id>.jpg` (head and shoulders with room around them) and `crops/<id>.webp` (a tight crop, used to find the right person in a group).

    python tools/portraits/portraits.py add --photos ../headshots --preview sheet.jpg 1642843 203999

Look at the sheet before committing. Take a player back out if it shows the wrong person, no jersey, a covered face or a broken outline:

    python tools/portraits/portraits.py remove 1642843

They go back to the jersey. File names carry a hash after the build, so readers get the new picture without clearing a cache.

Use only photos under a free license, with the player named in the caption or file name. `npm test` checks that every portrait has a credit and stays small.
