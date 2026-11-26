using System;

namespace ProjectZ.MapEdit
{
    // YDIK 0x021249F8. All ten slots share one unsigned16 counter.
    // Sprite animation timings come from all four native bomb NANR files.
    // Tick order: every slot's FSM, then active sprite animations, then global fade.
    public sealed class NdsBombController
    {
        public const int Capacity = 10;
        public const int ParticleAnimationTicks = 36;
        public const int DamageEvent = 53, FlashEvent = 55, StatusEvent = 58, ReleasedEvent = 0;
        sealed class Slot
        {
            public int State = 1, Type;
            public bool EffectsVisible, EmitParticles = true;
            public readonly bool[] Active = new bool[28];
            public readonly bool[] Playing = new bool[28];
            public readonly int[] Age = new int[28];
            public void Prepare(int type)
            {
                State = 2; Type = type; EffectsVisible = false; EmitParticles = true;
                Array.Clear(Active, 0, Active.Length); Array.Clear(Age, 0, Age.Length);
                for (int i = 0; i < Playing.Length; i++) Playing[i] = true;
            }
        }
        readonly Slot[] slots = new Slot[Capacity];
        ushort counter;
        int fadeStep = 200;
        public int Counter => counter;
        public int ActiveCount { get; private set; }
        public int BrightnessHundredths { get; private set; }
        public int TargetBrightnessHundredths { get; private set; }
        public NdsBombController() { for (int i = 0; i < Capacity; i++) slots[i] = new Slot(); }
        public int GetState(int slot) => slots[slot].State;
        public int GetSubtype(int slot) => slots[slot].Type;
        public bool IsActive(int slot) => slot >= 0 && slot < Capacity && slots[slot].State > 1;
        // Inventory/surface validation belongs to the caller and must precede this operation.
        public int TryPlace(int subtype)
        {
            if (subtype < 0 || subtype > 3) throw new ArgumentOutOfRangeException(nameof(subtype));
            for (int i = 0; i < Capacity; i++)
            {
                if (slots[i].State != 1) continue;
                slots[i].Prepare(subtype); counter = 0; ActiveCount++; return i;
            }
            return -1;
        }
        public void Clear()
        {
            counter = 0; ActiveCount = 0; BrightnessHundredths = TargetBrightnessHundredths = 0;
            for (int i = 0; i < Capacity; i++) { slots[i].Prepare(0); slots[i].State = 1; }
        }
        void Increment() { counter = unchecked((ushort)(counter + 1)); }
        void Release(int index, Action<int, int, int> emit)
        {
            var slot = slots[index]; slot.State = 1; slot.EffectsVisible = false; slot.EmitParticles = true;
            if (ActiveCount > 0) ActiveCount--;
            emit?.Invoke(index, ReleasedEvent, slot.Type);
        }
        static void ClearFinished(Slot slot)
        {
            for (int i = 0; i < slot.Active.Length; i++)
            {
                if (!slot.Active[i] || slot.Playing[i]) continue;
                slot.Active[i] = false;
                if (i == 8) slot.EmitParticles = false;
            }
        }
        public void Tick(Action<int, int, int> emit = null)
        {
            if (ActiveCount > 0)
            {
                for (int index = 0; index < Capacity; index++)
                {
                    var slot = slots[index];
                    switch (slot.State)
                    {
                        case 2: slot.State = 3; counter = 0; break;
                        case 3:
                            Increment(); if (counter > 240) { slot.State = 4; counter = 0; } break;
                        case 4:
                            Increment();
                            if (counter > 5)
                            {
                                slot.State = 5; counter = 0;
                                if (slot.Type == 3) { counter = 5; slot.EffectsVisible = false; }
                                else { slot.EffectsVisible = true; slot.Active[0] = true; }
                            }
                            break;
                        case 5:
                            Increment();
                            if (counter > 5)
                            {
                                counter = 0;
                                if (slot.Type == 3) slot.State = 8;
                                else { slot.State = 6; emit?.Invoke(index, DamageEvent, slot.Type); }
                            }
                            break;
                        case 6:
                            if (counter % 5 == 0)
                                for (int i = 1; i < 5; i++) if (!slot.Active[i]) { slot.Active[i] = true; break; }
                            if (counter % 3 == 0)
                                for (int i = 5; i < 8; i++) if (!slot.Active[i]) { slot.Active[i] = true; break; }
                            if (slot.EmitParticles)
                                for (int i = 8; i < 18; i++) if (!slot.Active[i])
                                { slot.Active[i] = slot.Playing[i] = true; slot.Age[i] = 0; break; }
                            ClearFinished(slot); Increment();
                            if (counter > 40) { counter = 0; slot.State = 7; }
                            if (counter == 10) emit?.Invoke(index, StatusEvent, slot.Type);
                            break;
                        case 7:
                            ClearFinished(slot);
                            bool any = false;
                            for (int i = 0; i < slot.Active.Length; i++) if (slot.Active[i]) { any = true; break; }
                            if (!any) Release(index, emit);
                            break;
                        case 8:
                            TargetBrightnessHundredths = 1600; fadeStep = 200; slot.State = 9; break;
                        case 9:
                            if (BrightnessHundredths == TargetBrightnessHundredths)
                            { slot.State = 10; counter = 0; emit?.Invoke(index, FlashEvent, slot.Type); }
                            break;
                        case 10:
                            Increment();
                            if (counter > 4)
                            {
                                // 0x02042FE0(0,3) is immediate reset, not a gradual fade-out.
                                BrightnessHundredths = TargetBrightnessHundredths = 0; Release(index, emit);
                            }
                            break;
                    }
                }
                foreach (var slot in slots)
                {
                    if (!slot.EffectsVisible) continue;
                    for (int i = 0; i < slot.Active.Length; i++)
                        if (slot.Active[i] && slot.Playing[i] && ++slot.Age[i] >= ParticleAnimationTicks)
                            slot.Playing[i] = false;
                }
            }
            int delta = TargetBrightnessHundredths - BrightnessHundredths;
            if (Math.Abs(delta) < fadeStep) BrightnessHundredths = TargetBrightnessHundredths;
            else if (delta > 0) BrightnessHundredths += fadeStep;
            else if (delta < 0) BrightnessHundredths -= fadeStep;
        }
    }
}
