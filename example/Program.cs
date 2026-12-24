// Sends one test shot. Needs the game's next update. In the game, open Settings, Launch monitor, Custom sender
// and follow the steps to its test page first.
using System;
using ParByDesign;

using var game = new GameLink("Example");
var shot = new Shot
{
    SpeedMph = Reading.Measured(120),
    LaunchDeg = Reading.Measured(16),
    DirectionDeg = Reading.Measured(-1),
    SpinRpm = Reading.Estimated(6500),
    AxisDeg = Reading.Estimated(-2)
};
Console.WriteLine(game.TrySendShot(shot, out int number, out string problem) ? $"Sent shot {number}." : problem);
