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
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using DPTDOOM;
using DPTDOOM.Video;

namespace DPTDOOMTest.UnitTests
{
    /// <summary>
    /// The camera path: the arithmetic the shot depends on, and the way a broken file is treated.
    ///
    /// Nothing here touches a world. A camera path is presentation, so its own rules - clamping,
    /// linear interpolation, unwrapped yaw - are all that can be wrong with it, and all of them are
    /// cheap to check without an IWAD.
    /// </summary>
    [TestClass]
    public class CameraPathTest
    {
        private static CameraPath Parse(params string[] lines)
        {
            var path = new CameraPath();
            path.Read(lines, "test");
            return path;
        }

        private static string[] Keys()
        {
            return new[]
            {
                "# tic   x     y      z   yaw pitch",
                "0     100    200    41   0   0",
                "70    800   1000    51   90  14"
            };
        }

        private static Fixed SampleAt(CameraPath path, double tic)
        {
            Fixed x, y, z, pitch;
            Angle angle;

            Assert.IsTrue(path.Sample(tic, out x, out y, out z, out angle, out pitch),
                "the path sampled at " + tic);

            return x;
        }

        [TestMethod]
        public void TheCameraHoldsStillBeforeTheFirstKeyAndAfterTheLast()
        {
            var path = Parse(Keys());

            // A path only has to describe the part of the take that moves; holding the ends means a
            // director does not have to repeat the first and last key at guessed tics.
            Assert.AreEqual(Fixed.FromInt(100).Data, SampleAt(path, -500).Data,
                "before the first key the camera sits on it");
            Assert.AreEqual(Fixed.FromInt(800).Data, SampleAt(path, 5000).Data,
                "after the last key it sits on that one");
        }

        [TestMethod]
        public void ItInterpolatesLinearlyBetweenKeys()
        {
            var path = Parse(Keys());

            // Halfway in tics is halfway in space.
            Assert.AreEqual(Fixed.FromInt(450).Data, SampleAt(path, 35).Data, "x at the midpoint");

            Fixed x, y, z, pitch;
            Angle angle;

            path.Sample(35, out x, out y, out z, out angle, out pitch);

            Assert.AreEqual(Fixed.FromInt(600).Data, y.Data);
            Assert.AreEqual(Fixed.FromInt(46).Data, z.Data);
            Assert.AreEqual(45.0, angle.ToDegree(), 0.01, "yaw interpolates as a number of degrees");
            Assert.AreEqual(Fixed.FromInt(7).Data, pitch.Data);
        }

        [TestMethod]
        public void YawIsNotWrappedSoAFullSpinIsExpressible()
        {
            // 350 to 10 is written as a 340-degree turn backwards, because that is what the numbers
            // say. A shortest-path rule would make a circle impossible to shoot.
            var path = Parse(
                "0   0 0 0 350 0",
                "70  0 0 0 10  0");

            Fixed x, y, z, pitch;
            Angle angle;

            path.Sample(35, out x, out y, out z, out angle, out pitch);

            Assert.AreEqual(180.0, angle.ToDegree(), 0.01,
                "halfway is 180, not zero: the numbers are not wrapped");
        }

        [TestMethod]
        public void YawBeyondAFullTurnKeepsTurning()
        {
            var path = Parse(
                "0   0 0 0 0   0",
                "70  0 0 0 540 0");

            Fixed x, y, z, pitch;
            Angle angle;

            path.Sample(35, out x, out y, out z, out angle, out pitch);

            // 540 is one and a half turns, so half of it is 270.
            Assert.AreEqual(270.0, angle.ToDegree(), 0.01);
        }

        [TestMethod]
        public void KeysOutOfOrderAreSortedRatherThanStoppingTheCamera()
        {
            var path = Parse(
                "70  800 0 0 0 0",
                "0   100 0 0 0 0");

            Assert.AreEqual(1, path.Problems.Count, "the sort is announced");
            Assert.IsTrue(path.Problems[0].Contains("sorted"), path.Problems[0]);
            Assert.AreEqual(Fixed.FromInt(450).Data, SampleAt(path, 35).Data,
                "and the path still flies between the two keys");
        }

        [TestMethod]
        public void ABrokenLineIsReportedAndTheRestOfThePathStillFlies()
        {
            var path = Parse(
                "0   100 0 0 0 0",
                "35  nope 0 0 0 0",
                "70  800 0 0 0 0");

            Assert.AreEqual(2, path.Count, "two good keys survived");
            Assert.AreEqual(1, path.Problems.Count, "one problem");
            Assert.IsTrue(path.Problems[0].StartsWith("test:2:"),
                "and it names the line: " + path.Problems[0]);
            Assert.AreEqual(Fixed.FromInt(450).Data, SampleAt(path, 35).Data);
        }

        [TestMethod]
        public void AShortLineIsReportedAsSuch()
        {
            var path = Parse("0 100 0");

            Assert.AreEqual(0, path.Count);
            Assert.AreEqual(1, path.Problems.Count);
            Assert.IsTrue(path.Problems[0].Contains("expected tic"), path.Problems[0]);
        }

        [TestMethod]
        public void CommentsAndSeparatorsAreIgnored()
        {
            var path = Parse(
                "# a comment",
                "; another comment, with a semicolon",
                "",
                "  0, 100, 200, 41, 0, 0   # trailing comment",
                "70 800 1000 51 90 14");

            Assert.AreEqual(0, path.Problems.Count, "nothing to report");
            Assert.AreEqual(2, path.Count);
            Assert.AreEqual(Fixed.FromInt(450).Data, SampleAt(path, 35).Data);
        }

        [TestMethod]
        public void AnEmptyPathSamplesNothingSoTheCameraStaysOnThePlayer()
        {
            var path = Parse("# nothing here");

            Fixed x, y, z, pitch;
            Angle angle;

            Assert.IsFalse(path.Sample(0, out x, out y, out z, out angle, out pitch));
        }

        [TestMethod]
        public void AMissingFileIsAProblemRatherThanACrash()
        {
            var path = CameraPath.Load(Path.Combine(Path.GetTempPath(),
                "dptdoom-no-such-camera-" + Guid.NewGuid().ToString("N") + ".txt"));

            Assert.AreEqual(0, path.Count);
            Assert.AreEqual(1, path.Problems.Count);
            Assert.IsTrue(path.Problems[0].Contains("not found"), path.Problems[0]);
        }
    }
}