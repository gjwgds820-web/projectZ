using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    public static class HuntingRopeGestureValidation
    {
        public static List<Vector2> Shape(Vector2 center, Vector2 radius, float degrees, int samples, bool clockwise, bool rough)
        {
            var result = new List<Vector2>();
            for (int i = 0; i <= samples; i++)
            {
                float a = degrees * Mathf.Deg2Rad * i / samples * (clockwise ? -1 : 1);
                float wobble = rough ? 1 + .14f * Mathf.Sin(a * 5) + .08f * Mathf.Cos(a * 3) : 1;
                result.Add(center + Vector2.Scale(radius, new Vector2(Mathf.Cos(a), Mathf.Sin(a))) * wobble);
            }
            return result;
        }
        [MenuItem("ProjectZ/Wildlife/Validate Freehand Rope Shapes")]
        public static void Validate()
        {
            var report = new List<string>();
            var center = new Vector2(500, 400); var body = new Rect(486, 388, 28, 24);
            void Check(string name, List<Vector2> shape, bool expected)
            {
                bool actual = HuntingRopeCapture.IsClosedLoop(shape, 27, 72) && HuntingRopeCapture.EnclosesBody(shape, body);
                if (actual != expected) throw new InvalidOperationException("Freehand rope: " + name);
                report.Add("PASS " + name);
            }
            Check("Small circle below old minimum length", Shape(center, new Vector2(28, 28), 360, 20, false, false), true);
            Check("Rough clockwise ellipse", Shape(center, new Vector2(75, 40), 360, 35, true, true), true);
            Check("Rough counterclockwise ellipse", Shape(center, new Vector2(75, 40), 360, 35, false, true), true);
            Check("Uneven circle with a 60-degree gap", Shape(center, new Vector2(65, 65), 300, 23, false, true), true);
            Check("Oval with a 40-degree gap", Shape(center, new Vector2(90, 40), 320, 22, true, true), true);
            Check("Sparse six-segment circle", Shape(center, new Vector2(40, 40), 360, 6, false, false), true);
            Check("Half-circle rejected", Shape(center, new Vector2(70, 70), 180, 30, false, false), false);
            Check("Short arc rejected", Shape(center, new Vector2(70, 70), 90, 20, false, false), false);
            Check("Loop beside the animal rejected", Shape(center + Vector2.right * 150, new Vector2(45, 45), 360, 30, false, true), false);
            Check("Tiny scribble inside animal rejected", Shape(center, new Vector2(4, 4), 360, 20, false, true), false);
            Check("Straight swipe rejected", new List<Vector2> { center + Vector2.left * 60, center + Vector2.left * 30, center, center + Vector2.right * 30, center + Vector2.right * 60 }, false);
            Directory.CreateDirectory("../Document/Validation");
            File.WriteAllLines("../Document/Validation/HuntingRope_Freehand_Validation.txt", report);
            Debug.Log("[Rope freehand] PASS " + report.Count + " shape checks.");
        }
    }
}
