# QTM tools

`qtm_json_to_clip.py` turns a QTM JSON export of a take (skeleton, 3 racket markers, wrist markers, and 2 table corner markers) into a coach clip for GhostCoach, without Blender. See the comment at the top of the script for options.

```
python Tools/qtm/qtm_json_to_clip.py pro-mocap-data/backhand_drive0009.json \
    Assets/Resources/GhostCoach/clips/backhand_drive.json --type backhand
```

The QTM file needs:
- the skeleton (`Skeletons`)
- the racket markers (`Racket1-3` or `p1-3`) and wrist markers (`x_RWristIn`/`x_RWristOut`, or `L` for left-handed)
- the table corner markers (`TableL`/`TableR`, `b1`/`b2`, `t1`/`t2`, or `bord0`/`bord1`)

The clip contains the body joints, head, racket pose, and detected strokes in table coordinates.
