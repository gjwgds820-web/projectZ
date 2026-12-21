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
        [MenuItem("Tools/Project Z/Wildlife/Validate Native Rope Shapes")]
        public static void Validate()
        {
            var report = new List<string>();
            bool Classify(int[,] coordinates, int count, out NdsEnclosurePoint center)
            {
                var slots = new NdsEnclosureSlot[20];
                for (int i = 0; i < coordinates.GetLength(0); i++)
                    slots[i] = new NdsEnclosureSlot(NdsEnclosurePoint.Pixels(coordinates[i, 0], coordinates[i, 1]));
                return NdsEnclosureRules.Classify(slots, count, out center);
            }
            void Check(string name, bool condition)
            {
                if (!condition) throw new InvalidOperationException("Native enclosure: " + name);
                report.Add("PASS " + name);
            }
            int[,] open = { {10,50}, {20,20}, {50,10}, {80,20}, {90,50}, {50,90} };
            Check("Ordered extrema accept an open six-point arc", Classify(open, 6, out var center));
            Check("Native center is not bounding-box center", center.X < 40 * 4096 && center.Y < 40 * 4096);
            Check("Counter below six rejected", !Classify(open, 5, out _));
            Check("Scrambled extrema rejected", !Classify(new int[,] { {10,50}, {50,10}, {50,90}, {90,50}, {70,60}, {40,70} }, 6, out _));
            Check("96-pixel box includes edge", NdsEnclosureRules.Overlaps(100, 100, 148, 99, 150, 101));
            Check("96-pixel box excludes beyond edge", !NdsEnclosureRules.Overlaps(100, 100, 149, 99, 150, 101));
            var stroke = new NdsEnclosureStroke();
            stroke.AdvanceFrame(100, 100);
            for (int i = 1; i < 19; i++) stroke.AdvanceFrame(100, 100);
            Check("Sample remains active through tick19", stroke.Slots[0].Active);
            stroke.AdvanceFrame(100, 100);
            Check("Sample expires on tick20", !stroke.Slots[0].Active && stroke.SampleCounter == 0);
            Directory.CreateDirectory("../Document/Validation");
            File.WriteAllLines("../Document/Validation/HuntingRope_Freehand_Validation.txt", report);
            Debug.Log("[Native rope gesture] PASS " + report.Count + " static-derived checks.");
        }
    }
}