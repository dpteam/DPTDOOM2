//
// Copyright (C) 2026 DartPower Team
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation; either version 2 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace DPTDOOM.Video
{
    /// <summary>
    /// A camera flown along key frames, for the frame-sequence render mode.
    ///
    /// This is the difference between a fixed shot and footage: a camera that moves. It is
    /// **presentation, not game state** - the world is never told where the camera is - so a take
    /// from a path and a take from the player's eyes are the same run and produce the same world
    /// hash. Everything about the class follows from that one rule: it is sampled after the tic has
    /// been simulated, it writes only the renderer's view fields, and it never touches a mobj.
    ///
    /// The file is one key per line, in world tics:
    ///
    /// <code>
    /// # tic    x      y      z    yaw  pitch
    ///   0      1056  -3616   41   180    0
    ///   35     1056  -3400   60   200    4
    ///   70     1600  -3200   90   180    0
    /// </code>
    ///
    /// All five numbers are interpolated linearly, and nothing wraps:
    ///
    ///  - **yaw is a raw number of degrees**, not an angle between 0 and 360. 350 to 10 turns
    ///    backwards 340 degrees, because that is what is written; write 370 for the short way, and
    ///    0 to 720 for a full spin. A shortest-path rule would make a full spin impossible, and a
    ///    camera that cannot spin is a camera that cannot shoot a circle.
    ///  - **pitch is the same unit as <c>-pitch</c>**: a horizon shift in pixels, clamped by the
    ///    renderer to a third of the window. One unit in the engine beats two that need a
    ///    conversion table nobody remembers.
    ///  - before the first key and after the last one the camera holds still, so a path only has to
    ///    describe the part of the take that moves.
    ///
    /// A broken line is reported with its number and skipped; the rest of the path is still flown.
    /// Refusing the whole file would leave a director with a take of nothing and one error, where a
    /// path with one bad key still gives the shot.
    /// </summary>
    public sealed class CameraPath
    {
        private struct Key
        {
            public double Tic;
            public double X;
            public double Y;
            public double Z;
            public double Yaw;
            public double Pitch;
        }

        private readonly List<Key> keys = new List<Key>();

        /// <summary>What went wrong while reading, one line each, with the file line number.</summary>
        public readonly List<string> Problems = new List<string>();

        /// <summary>The name the path was read from, for messages and the manifest.</summary>
        public string Name { get; private set; }

        public int Count
        {
            get { return keys.Count; }
        }

        public CameraPath()
        {
            Name = "";
        }

        /// <summary>Reads a path from a file; a missing file gives an empty path and a problem.</summary>
        public static CameraPath Load(string path)
        {
            var path2 = new CameraPath();
            path2.Name = path;

            if (!File.Exists(path))
            {
                path2.Problems.Add("camera path not found: " + path);
                return path2;
            }

            var lines = File.ReadAllLines(path);

            path2.Read(lines, path);

            return path2;
        }

        /// <summary>Reads a path from lines, which is also how the test drives it.</summary>
        public void Read(string[] lines, string name)
        {
            Name = name;

            for (var i = 0; i < lines.Length; i++)
            {
                var text = lines[i];

                var comment = text.IndexOf('#');
                if (comment >= 0)
                {
                    text = text.Substring(0, comment);
                }

                comment = text.IndexOf(';');
                if (comment >= 0)
                {
                    text = text.Substring(0, comment);
                }

                text = text.Trim();

                if (text.Length == 0)
                {
                    continue;
                }

                var parts = text.Split(new[] { ' ', '\t', ',' },
                                       StringSplitOptions.RemoveEmptyEntries);

                if (parts.Length < 6)
                {
                    Problems.Add(name + ":" + (i + 1) + ": expected tic, x, y, z, yaw and pitch");
                    continue;
                }

                var values = new double[6];
                var ok = true;

                for (var part = 0; part < 6; part++)
                {
                    if (!double.TryParse(parts[part], NumberStyles.Float,
                                         CultureInfo.InvariantCulture, out values[part]))
                    {
                        Problems.Add(name + ":" + (i + 1) + ": '" + parts[part] +
                                     "' is not a number");
                        ok = false;
                        break;
                    }
                }

                if (!ok)
                {
                    continue;
                }

                var key = new Key();
                key.Tic = values[0];
                key.X = values[1];
                key.Y = values[2];
                key.Z = values[3];
                key.Yaw = values[4];
                key.Pitch = values[5];

                keys.Add(key);
            }

            // Sorted because the sampler walks the list once: an out-of-order file would otherwise
            // stop the camera at the first key and hold it there for the rest of the take, which
            // looks like a broken path rather than like a mistake in the file.
            var sorted = true;

            for (var i = 1; i < keys.Count; i++)
            {
                if (keys[i].Tic < keys[i - 1].Tic)
                {
                    sorted = false;
                    break;
                }
            }

            if (!sorted)
            {
                keys.Sort(CompareKeys);
                Problems.Add(name + ": keys were not in tic order; sorted them");
            }
        }

        private static int CompareKeys(Key a, Key b)
        {
            return a.Tic.CompareTo(b.Tic);
        }

        /// <summary>
        /// The camera at a moment, in world tics, where the fraction is the part of the tic the
        /// frame sits in.
        ///
        /// Sampling at a fractional tic rather than a whole one is what makes a slow pan smooth: at
        /// two frames per tic, sampling by tic alone would give each pair the same camera and the
        /// move would visibly step.
        /// </summary>
        public bool Sample(double tic, out Fixed x, out Fixed y, out Fixed z,
                           out Angle angle, out Fixed pitch)
        {
            x = Fixed.Zero;
            y = Fixed.Zero;
            z = Fixed.Zero;
            angle = Angle.Ang0;
            pitch = Fixed.Zero;

            if (keys.Count == 0)
            {
                return false;
            }

            if (keys.Count == 1 || tic <= keys[0].Tic)
            {
                Assign(keys[0], out x, out y, out z, out angle, out pitch);
                return true;
            }

            var last = keys[keys.Count - 1];

            if (tic >= last.Tic)
            {
                Assign(last, out x, out y, out z, out angle, out pitch);
                return true;
            }

            for (var i = 0; i + 1 < keys.Count; i++)
            {
                var from = keys[i];
                var to = keys[i + 1];

                if (tic < from.Tic || tic > to.Tic)
                {
                    continue;
                }

                var span = to.Tic - from.Tic;
                var t = span <= 0 ? 0.0 : (tic - from.Tic) / span;

                x = Fixed.FromDouble(from.X + (to.X - from.X) * t);
                y = Fixed.FromDouble(from.Y + (to.Y - from.Y) * t);
                z = Fixed.FromDouble(from.Z + (to.Z - from.Z) * t);
                angle = Angle.FromDegree(from.Yaw + (to.Yaw - from.Yaw) * t);
                pitch = Fixed.FromDouble(from.Pitch + (to.Pitch - from.Pitch) * t);
                return true;
            }

            // Between two keys with the same tic: the later one wins, matching "the last thing
            // written is what the file means".
            Assign(last, out x, out y, out z, out angle, out pitch);
            return true;
        }

        private static void Assign(Key key, out Fixed x, out Fixed y, out Fixed z,
                                   out Angle angle, out Fixed pitch)
        {
            x = Fixed.FromDouble(key.X);
            y = Fixed.FromDouble(key.Y);
            z = Fixed.FromDouble(key.Z);
            angle = Angle.FromDegree(key.Yaw);
            pitch = Fixed.FromDouble(key.Pitch);
        }
    }
}
