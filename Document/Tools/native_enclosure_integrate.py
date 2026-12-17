from pathlib import Path
root=Path(r'D:\project\projectZ')
p=root/'Client/Assets/ProjectZ/Scripts/Hunting/Capture/HuntingRopeCapture.cs'
s=p.read_text(encoding='utf-8-sig')
def replace(old,new):
 global s
 if s.count(old)!=1: raise ValueError('Expected unique edit: '+old[:90])
 s=s.replace(old,new)
replace('        bool tooLong;\n        float PixelScale => Mathf.Max(.5f, Screen.height / 720f);', '''        readonly NdsEnclosureStroke nativeStroke = new NdsEnclosureStroke();
        double nextStrokeTick;
        float NativePixelScale => input.targetCamera.pixelHeight / 192f;
        Vector2 NativePoint(Vector2 screen) => new Vector2((screen.x - input.targetCamera.pixelRect.xMin) / NativePixelScale,
            (input.targetCamera.pixelRect.yMax - screen.y) / NativePixelScale);
        Vector2 ScreenPoint(NdsEnclosurePoint point) => new Vector2(input.targetCamera.pixelRect.xMin + point.X / 4096f * NativePixelScale,
            input.targetCamera.pixelRect.yMax - point.Y / 4096f * NativePixelScale);
        void SampleStroke(Vector2 position)
        {
            var point = NativePoint(position);
            nativeStroke.AdvanceFrame(Mathf.FloorToInt(point.x), Mathf.FloorToInt(point.y));
            points.Clear();
            // Draw the still-live samples in chronological order; classification
            // below intentionally reads the original physical slot order instead.
            for (int n = 0; n < NdsEnclosureRules.SlotCount; n++)
            {
                var slot = nativeStroke.Slots[(nativeStroke.NextSlot + n) % NdsEnclosureRules.SlotCount];
                if (slot.Active) points.Add(ScreenPoint(slot.Point));
            }
        }''')
replace('            points.Add(position);\n            return true;\n        }\n        public void MoveGesture', '''            SampleStroke(position);
            nextStrokeTick = Time.timeAsDouble + 1d / NdsRopeRules.TicksPerSecond;
            return true;
        }
        public void MoveGesture''')
replace('''            if (points.Count > 0 && Vector2.Distance(points[points.Count - 1], position) < 2 * PixelScale) return;
            if (points.Count >= 512) { tooLong = true; return; }
            points.Add(position);''', '''            while (Time.timeAsDouble + 1e-9 >= nextStrokeTick)
            {
                SampleStroke(position);
                nextStrokeTick += 1d / NdsRopeRules.TicksPerSecond;
            }''')
replace('''            if (!OwnsPointer) return false;
            MoveGesture(position);
            if (!OwnsPointer) return false;''', '''            if (!OwnsPointer) return false;
            if (IsPulling) MoveGesture(position);
            else
            {
                // Release classifies the existing trail; NDS does not append a
                // release point or advance sample animations before this check.
                PointerPosition = position;
                if (!input.targetCamera.pixelRect.Contains(position) || input.IsOverUI(position)) CancelGesture();
            }
            if (!OwnsPointer) return false;''')
a=s.index('        bool TryBindLoop()')
b=s.index('        void AlertNearby(',a)
s=s[:a]+'''        bool TryBindLoop()
        {
            if (input.area == null || !NdsEnclosureRules.Classify(nativeStroke.Slots, nativeStroke.SampleCounter, out var nativeCenter)) return false;
            var center = ScreenPoint(nativeCenter);
            int centerX = nativeCenter.X >> 12, centerY = nativeCenter.Y >> 12;
            HuntingCaptureTarget best = null;
            int greatestY = -4096, slotIndex = 0;
            // 0x02065818: scan 32 actor slots and append each overlapping actor
            // that establishes a new Y maximum. Every appended actor is marked.
            foreach (var animal in input.area.Animals)
            {
                if (slotIndex++ >= 32) break;
                if (animal == null || !animal.isActiveAndEnabled || animal.IsHidden
                    || !input.TryScreenBounds(animal, out var rect, out _)) continue;
                var target = animal.GetComponent<HuntingCaptureTarget>();
                if (target == null || target.IsExhausted || target.IsCollected) continue;
                var topLeft = NativePoint(new Vector2(rect.xMin, rect.yMax));
                var bottomRight = NativePoint(new Vector2(rect.xMax, rect.yMin));
                if (!NdsEnclosureRules.Overlaps(centerX, centerY, Mathf.FloorToInt(topLeft.x), Mathf.FloorToInt(topLeft.y),
                    Mathf.FloorToInt(bottomRight.x), Mathf.FloorToInt(bottomRight.y))) continue;
                int y = Mathf.FloorToInt(NativePoint(input.ProjectCapturePoint(animal.SurfacePosition)).y * 4096);
                if (y <= greatestY) continue;
                greatestY = y;
                if (target.Bind(this)) best = target;
            }
            AlertNearby(center, best);
            if (best == null) return false;
            BoundTarget = SelectedTarget = best;
            RopeState = null; IsPulling = false; tickSecondsRemaining = 0;
            points.Clear();
            Message = "Roped. Touch the animal again and drag to pull.";
            return true;
        }
''' +s[b:]
replace('float radius = animal.IsSleeping ? sleepingRadius : awakeRadius;', 'float radius = animal.IsDrowsy ? sleepingRadius : awakeRadius;')
replace('OwnsPointer = IsPulling = tooLong = false;', 'OwnsPointer = IsPulling = false;\n            nativeStroke.Clear(); nextStrokeTick = 0;')
a=s.index('        public static bool IsClosedLoop(')
s=s[:a]+'    }\n}\n'
p.write_text(s,encoding='utf-8')
print('Updated native enclosure sampling, classifier, candidate query and drowsy alert radius.')