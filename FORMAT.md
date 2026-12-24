# Par By Design shot format, version 1

**Not in the game yet.** The game's next update is the first one that reads this format. Anything marked "Coming soon" arrives in an update after that.

Send one JSON object per UDP packet to `127.0.0.1` port `29118`, from the same PC, at most 1,024 bytes. In the game choose **Settings → Launch monitor → Custom sender**. The game doesn't reply.

## A shot

```json
{"format":"parbydesign","version":1,"kind":"shot","DeviceID":"My monitor","ShotNumber":12,
 "speedMph":148.3,"launchDeg":12.1,"directionDeg":-1.4,"spinRpm":2680,"axisDeg":-7.8,
 "clubMph":101.2,"pathDeg":-2.1,
 "measured":["speedMph","launchDeg","directionDeg","clubMph","pathDeg"],"estimated":["spinRpm","axisDeg"]}
```

| Field | Range | Needed |
| --- | --- | --- |
| `format`, `version`, `kind` | `"parbydesign"`, `1`, `"shot"` | Yes |
| `DeviceID` | Text, up to 96 characters | Yes |
| `ShotNumber` | Whole number from 0. New for each shot, the same for a resend | Yes |
| `speedMph` | 10 to 230, or from 0.5 with the putter selected | Yes |
| `launchDeg` | -10 to 70. Below 0 is played as 0 | Yes |
| `directionDeg` | -40 to 40, right is positive | Yes |
| `spinRpm`, `axisDeg` | 0 to 16000, and -90 to 90 with right positive | No |
| `backSpinRpm`, `sideSpinRpm` | -16000 to 16000. Used for spin or axis when those are missing | No |
| `carryYd` | 0 to 600. Shown only, never used for the flight | No |
| `clubMph` | 0 to 180 | No |
| `pathDeg` | -90 to 90, moving right of target is positive | No |
| `attackDeg` | -90 to 90, hitting up is positive | No |
| `faceDeg` | -90 to 90, to the target line, pointing right is positive | No |
| `clubLoftDeg`, `clubLieDeg` | -90 to 90, at impact, as the monitor reports them | No |
| `impactMph` | 0 to 180, club speed at impact | Coming soon |
| `impactUpMm`, `impactToeMm` | -100 to 100, from the center of the face. Up and toward the toe are positive | Coming soon |
| `closureDegPerSec` | -20000 to 20000, a closing face is positive | Coming soon |

Right means right of the target for left-handed players too. Club values are shown to the player and never change the flight.

## Rules

- **Leave out what you don't have**, or send `null`. Never send 0 for it. A 0 is kept as a real reading, except that zero spin on a ball in the air is replaced, because that can't happen.
- **Say what was measured.** List field names under `measured` or `estimated`. A name in neither list, or in both, counts as unknown.
- A bad optional value is dropped and the shot is kept. A bad or missing needed value loses the shot.
- With no spin, the game estimates it from the club, with less on a topped shot launched under 4°. With no axis, the ball flies straight.
- Shots are ignored when it isn't the player's turn, or while Settings is open anywhere but the launch monitor's connect and test pages.
- You can send the fields marked "Coming soon" now. The game ignores them until then.
- Coming soon: back spin below 0 is topspin when `launchDeg` is 10 or lower and no axis is sent. Until then it is played as ordinary back spin.
- Unknown fields are ignored. Any other version number is refused.

## Club data that comes later (coming soon)

The game ignores this message for now. Until then, send club values with the shot.

```json
{"format":"parbydesign","version":1,"kind":"club","DeviceID":"My monitor","ShotNumber":12,
 "clubMph":101.2,"pathDeg":-2.1,"measured":["clubMph","pathDeg"]}
```

Send the shot first, then `"kind":"club"` with the same `DeviceID` and `ShotNumber`, within 30 seconds. Values already sent with the shot are kept.

## Ready and ball seen

```json
{"format":"parbydesign","version":1,"kind":"status","ready":true,"ballSeen":null}
```

`ready` and `ballSeen` can each be `true`, `false`, or `null` for unknown. Leaving one out also means unknown. Send a status on every change and about every 5 seconds. Never send a fixed value for something the monitor doesn't report.
