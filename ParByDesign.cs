// Sends launch monitor shots to Par By Design, using its own shot format, version 1. MIT license.
// One file, no packages. Needs .NET 6 or later.
//
//   using var game = new ParByDesign.GameLink("My monitor");
//   game.SetStatus(ready: true, ballSeen: null);
//   var shot = new ParByDesign.Shot { SpeedMph = 148.3, LaunchDeg = 12.1, DirectionDeg = -1.4 };
//   shot.SpinRpm = ParByDesign.Reading.Estimated(2680);
//   if (!game.TrySendShot(shot, out int number, out string problem)) Log(problem);

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;

namespace ParByDesign
{
    public enum Origin { Unknown, Measured, Estimated }

    /// <summary>One value, and whether the monitor measured it. A plain number converts to Unknown.</summary>
    public readonly struct Reading
    {
        public readonly double Value;
        public readonly Origin Origin;
        public Reading(double value, Origin origin) { Value = value; Origin = origin; }
        public static Reading Measured(double value) => new Reading(value, Origin.Measured);
        public static Reading Estimated(double value) => new Reading(value, Origin.Estimated);
        public static implicit operator Reading(double value) => new Reading(value, Origin.Unknown);
        public static implicit operator Reading(int value) => new Reading(value, Origin.Unknown);
        public static implicit operator Reading(decimal value) => new Reading((double)value, Origin.Unknown);
    }

    /// <summary>Club readings. All optional. Leave a value null when it isn't known. Don't use 0 for unknown.</summary>
    public class ClubReadings
    {
        public Reading? ClubMph { get; set; }
        public Reading? PathDeg { get; set; }
        public Reading? AttackDeg { get; set; }
        public Reading? FaceDeg { get; set; }
        public Reading? ClubLoftDeg { get; set; }
        public Reading? ClubLieDeg { get; set; }
        /// <summary>Club speed at the moment of impact, if the monitor gives it apart from ClubMph.</summary>
        public Reading? ImpactMph { get; set; }
        /// <summary>Where the ball met the face, in mm from its center. Higher on the face is positive.</summary>
        public Reading? ImpactUpMm { get; set; }
        /// <summary>Where the ball met the face, in mm from its center. Toward the toe is positive.</summary>
        public Reading? ImpactToeMm { get; set; }
        /// <summary>How fast the face was turning at impact, in degrees per second. Closing is positive.</summary>
        public Reading? ClosureDegPerSec { get; set; }

        internal virtual IEnumerable<(string Name, Reading? Value, double Min, double Max)> Fields()
        {
            yield return ("clubMph", ClubMph, 0, 180);
            yield return ("pathDeg", PathDeg, -90, 90);
            yield return ("attackDeg", AttackDeg, -90, 90);
            yield return ("faceDeg", FaceDeg, -90, 90);
            yield return ("clubLoftDeg", ClubLoftDeg, -90, 90);
            yield return ("clubLieDeg", ClubLieDeg, -90, 90);
            yield return ("impactMph", ImpactMph, 0, 180);
            yield return ("impactUpMm", ImpactUpMm, -100, 100);
            yield return ("impactToeMm", ImpactToeMm, -100, 100);
            yield return ("closureDegPerSec", ClosureDegPerSec, -20000, 20000);
        }
    }

    /// <summary>A shot. Speed, launch and direction are needed. The rest is optional.</summary>
    public sealed class Shot : ClubReadings
    {
        /// <summary>Ball speed in mph.</summary>
        public Reading? SpeedMph { get; set; }
        /// <summary>Vertical launch angle.</summary>
        public Reading? LaunchDeg { get; set; }
        /// <summary>Horizontal launch angle. Right of the target is positive.</summary>
        public Reading? DirectionDeg { get; set; }
        public Reading? SpinRpm { get; set; }
        /// <summary>Spin axis tilt. Positive curves right.</summary>
        public Reading? AxisDeg { get; set; }
        /// <summary>Used for spin or axis when those are missing.</summary>
        public Reading? BackSpinRpm { get; set; }
        /// <summary>Positive curves right.</summary>
        public Reading? SideSpinRpm { get; set; }
        /// <summary>Shown only. The game flies the ball itself.</summary>
        public Reading? CarryYd { get; set; }

        internal override IEnumerable<(string Name, Reading? Value, double Min, double Max)> Fields()
        {
            yield return ("speedMph", SpeedMph, .5, 230);
            yield return ("launchDeg", LaunchDeg, -10, 70);
            yield return ("directionDeg", DirectionDeg, -40, 40);
            yield return ("spinRpm", SpinRpm, 0, 16000);
            yield return ("axisDeg", AxisDeg, -90, 90);
            yield return ("backSpinRpm", BackSpinRpm, -16000, 16000);
            yield return ("sideSpinRpm", SideSpinRpm, -16000, 16000);
            yield return ("carryYd", CarryYd, 0, 600);
            foreach (var field in base.Fields()) yield return field;
        }
    }

    /// <summary>The link to the game on this PC. Safe to call from any thread. Never throws after it is created.</summary>
    public sealed class GameLink : IDisposable
    {
        public const int Port = 29118;
        public static readonly TimeSpan StatusEvery = TimeSpan.FromSeconds(5);

        /// <summary>
        /// True when something on this PC is listening for shots, false when nothing is.
        /// The game never replies, so this can't tell whether it took a shot.
        /// </summary>
        public bool Listening { get { lock (gate) return listening; } }
        /// <summary>Raised on a background thread when Listening changes.</summary>
        public event Action<bool>? ListeningChanged;

        private readonly object gate = new object();
        private readonly string device;
        private readonly int port;
        private readonly Timer timer;
        private Socket? socket;
        private int lastNumber;
        private bool? ready, ballSeen;
        private bool listening, told, closed;

        /// <param name="deviceName">The launch monitor's name, such as "My monitor". Cut to 32 characters.</param>
        public GameLink(string deviceName) : this(deviceName, Port) { }

        internal GameLink(string deviceName, int port)
        {
            device = (deviceName ?? "").Replace("\0", "").Trim();
            if (device.Length > 32) device = device.Substring(0, char.IsHighSurrogate(device[31]) ? 31 : 32).Trim();
            if (device.Length == 0) device = "Launch monitor";
            this.port = port;
            // The game ignores a shot number it has already had from this device.
            // Starting from the clock keeps numbers new after a restart.
            lastNumber = (int)((DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 1767225600L) & 0x3fffffff);
            timer = new Timer(_ => SendStatus(), null, TimeSpan.Zero, StatusEvery);
        }

        /// <summary>
        /// Call on every change. It is repeated every 5 seconds. Use null for anything the monitor
        /// doesn't report. Never pass a fixed true or false. Each shot sets both back to null.
        /// </summary>
        public void SetStatus(bool? ready, bool? ballSeen)
        {
            lock (gate) { this.ready = ready; this.ballSeen = ballSeen; }
            SendStatus();
        }

        /// <summary>Sends one shot. Call once for each shot, when its ball readings are final.</summary>
        /// <param name="number">The shot's number, for TrySendClub.</param>
        /// <param name="problem">Why it wasn't sent, in plain words. Empty when it was.</param>
        public bool TrySendShot(Shot shot, out int number, out string problem)
        {
            number = 0;
            problem = "";
            if (shot == null) { problem = "No shot."; return false; }
            problem = Check(shot.SpeedMph, "Ball speed", .5, 230) ?? Check(shot.LaunchDeg, "Launch angle", -10, 70)
                ?? Check(shot.DirectionDeg, "Direction", -40, 40) ?? "";
            if (problem.Length > 0) return false;
            bool sent;
            lock (gate)
            {
                number = ++lastNumber;
                ready = ballSeen = null;
                sent = Send(Message("shot", number, shot));
            }
            Tell();
            if (!sent) problem = "Par By Design isn't listening on this PC.";
            return sent;
        }

        /// <summary>
        /// Adds club readings that arrive after the ball. Send within 30 seconds of the shot.
        /// Coming soon: the game ignores these for now.
        /// </summary>
        public bool TrySendClub(int number, ClubReadings club)
        {
            if (club == null) return false;
            bool sent;
            lock (gate) sent = Send(Message("club", number, club));
            Tell();
            return sent;
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (closed) return;
                closed = true;
                listening = false;
                timer.Dispose();
                socket?.Dispose();
                socket = null;
            }
        }

        private static string? Check(Reading? reading, string name, double min, double max)
        {
            if (reading == null) return name + " is missing.";
            double value = reading.Value.Value;
            return value >= min && value <= max ? null : name + " is outside " + min + " to " + max + ".";
        }

        private byte[] Message(string kind, int number, ClubReadings? values)
        {
            using var stream = new MemoryStream();
            using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
            {
                json.WriteStartObject();
                json.WriteString("format", "parbydesign");
                json.WriteNumber("version", 1);
                json.WriteString("kind", kind);
                if (values == null)
                {
                    if (ready.HasValue) json.WriteBoolean("ready", ready.Value); else json.WriteNull("ready");
                    if (ballSeen.HasValue) json.WriteBoolean("ballSeen", ballSeen.Value); else json.WriteNull("ballSeen");
                }
                else
                {
                    json.WriteString("DeviceID", device);
                    json.WriteNumber("ShotNumber", number);
                    var marks = new Dictionary<Origin, List<string>>();
                    foreach (var (name, reading, min, max) in values.Fields())
                    {
                        // An optional value that can't be right is left out, and the shot is kept.
                        if (reading == null || !(reading.Value.Value >= min && reading.Value.Value <= max)) continue;
                        json.WriteNumber(name, Math.Round(reading.Value.Value, 3));
                        if (!marks.TryGetValue(reading.Value.Origin, out var list)) marks[reading.Value.Origin] = list = new List<string>();
                        list.Add(name);
                    }
                    foreach (var (origin, key) in new[] { (Origin.Measured, "measured"), (Origin.Estimated, "estimated") })
                    {
                        if (!marks.TryGetValue(origin, out var list)) continue;
                        json.WriteStartArray(key);
                        foreach (string name in list) json.WriteStringValue(name);
                        json.WriteEndArray();
                    }
                }
                json.WriteEndObject();
            }
            return stream.ToArray();
        }

        private void SendStatus()
        {
            lock (gate) Send(Message("status", 0, null));
            Tell();
        }

        // Windows reports "connection reset" on the socket when nothing has the port open.
        private bool Send(byte[] message)
        {
            if (closed) return false;
            try
            {
                if (socket == null)
                {
                    socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                    socket.Connect(IPAddress.Loopback, port);
                }
                socket.Send(message);
                if (socket.Poll(20000, SelectMode.SelectRead)) socket.Receive(new byte[1]);
                listening = true;
            }
            catch (Exception error) when (error is SocketException || error is ObjectDisposedException)
            {
                socket?.Dispose();
                socket = null;
                listening = false;
            }
            return listening;
        }

        private void Tell()
        {
            bool now;
            lock (gate)
            {
                if (closed || told == listening) return;
                told = now = listening;
            }
            try { ListeningChanged?.Invoke(now); } catch { /* a listener's fault must not stop the shots */ }
        }
    }
}
