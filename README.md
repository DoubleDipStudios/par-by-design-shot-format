# Send shots to Par By Design

Par By Design is a golf simulator for Windows. Any launch monitor app on the same PC can send it shots.

**Not in the game yet.** The game's next update is the first one that reads this format. Anything marked "Coming soon" arrives in an update after that.

- `ParByDesign.cs` is one C# file for .NET 6 or later. It needs no packages.
- `FORMAT.md` describes the messages, for other languages.
- `example` sends one test shot.

Anyone may use the format, in free or paid apps. The files here are under the MIT license.

## Example

```csharp
// When the user connects
var game = new ParByDesign.GameLink("My monitor");
game.ListeningChanged += on => ShowConnected(on);   // called on a background thread

// When the monitor's state changes. Use null if it doesn't say.
game.SetStatus(ready: true, ballSeen: null);

// Once for each shot
var shot = new ParByDesign.Shot
{
    SpeedMph     = ParByDesign.Reading.Measured(148.3),
    LaunchDeg    = ParByDesign.Reading.Measured(12.1),
    DirectionDeg = ParByDesign.Reading.Measured(-1.4),
    SpinRpm      = ParByDesign.Reading.Estimated(2680),
    AxisDeg      = -7.8                             // a plain number if you don't know which
};
if (!game.TrySendShot(shot, out int number, out string problem)) Log(problem);

// Only if club data comes after the ball. Coming soon: ignored for now.
game.TrySendClub(number, new ParByDesign.ClubReadings { ClubMph = 101.2 });

// When the user disconnects
game.Dispose();
```

## Values

| Value | Unit | Needed |
| --- | --- | --- |
| `SpeedMph` | mph | Yes |
| `LaunchDeg` | Degrees up | Yes |
| `DirectionDeg` | Degrees, right of target is positive | Yes |
| `SpinRpm` | rpm | No |
| `AxisDeg` | Degrees, positive curves right | No |
| `BackSpinRpm`, `SideSpinRpm` | rpm, used when spin or axis is missing | No |
| `CarryYd` | Yards, shown only | No |
| `ClubMph` | mph | No |
| `PathDeg`, `FaceDeg` | Degrees to the target line, right is positive | No |
| `AttackDeg` | Degrees, hitting up is positive | No |
| `ClubLoftDeg`, `ClubLieDeg` | Degrees at impact | No |
| `ImpactMph` | Club speed at impact, in mph | Coming soon |
| `ImpactUpMm`, `ImpactToeMm` | Where the ball met the face, in mm from its center. Up and toward the toe are positive | Coming soon |
| `ClosureDegPerSec` | How fast the face was closing, in degrees per second | Coming soon |

- You can send the values marked "Coming soon" now. The game ignores them until then.
- Leave a value out if you don't know it. Don't send 0.
- Club values are shown to the player. The ball flies on the ball values alone.
- Only pass ready and ball states that the monitor really reports. Set them again after each shot.
- `Listening` means something on the PC has the port open. The game doesn't confirm shots.

## Try it

Once the update is out, open **Settings → Launch monitor → Custom sender** in the game and follow the steps to its test page. Then send a shot.
