"""Additional native ARM checks for circle release, retouch and strong-pull commands.
Usage and dependencies are the same as verify_nds_rope.py. No ROM bytes are exported.
Circle geometry and event queues are fixtures; the state transitions execute natively.
"""
import pathlib, runpy
native = runpy.run_path(str(pathlib.Path(__file__).with_name('verify_nds_rope.py')))
globals().update({k: v for k, v in native.items() if not k.startswith('__')})

class Flow(NativeRope):
    def __init__(self):
        self.input_events = set()
        self.sent = []
        self.direct_sent = []
        self.broadcasts = []
        self.movement_modes = []
        self.lookup_ids = []
        self.circle_ok = True
        self.circle_calls = 0
        super().__init__()
        self.write(0x0212e240, 0)
        self.write(0x0212e274, 0)
    def hook(self, u, a, size, user):
        if a == 0x02065c98:
            self.lookup_ids.append(self.reg(UC_ARM_REG_R1))
            u.reg_write(UC_ARM_REG_R0, MON)
        elif a == 0x02043594:
            u.reg_write(UC_ARM_REG_R0, int(self.reg(UC_ARM_REG_R1) in self.input_events))
        elif a == 0x02065910:
            self.sent.append(self.reg(UC_ARM_REG_R2))
        elif a == 0x02043530:
            self.direct_sent.append(self.reg(UC_ARM_REG_R1))
        elif a == 0x02065938:
            self.broadcasts.append(self.reg(UC_ARM_REG_R1))
        elif a == 0x0212148c:
            return  # Execute the native write of the disturbance origin and strength.
        elif a == 0x02002b8c:
            # Emulate the DS square-root unit for the actual reaction handler.
            left, right = self.reg(UC_ARM_REG_R0), self.reg(UC_ARM_REG_R1)
            squared = sum((self.get(left + i) - self.get(right + i)) ** 2 for i in (0, 4, 8))
            u.reg_write(UC_ARM_REG_R0, (math.isqrt(4 * squared) + 1) >> 1)
        elif a == 0x0207bd60:
            u.reg_write(UC_ARM_REG_R0, 0)  # Passable tile fixture.
        elif a == 0x02110e54:
            self.movement_modes.append(self.reg(UC_ARM_REG_R1))
        elif a == 0x0203dec4:
            pass  # Sound output.
        elif a in (0x0210f200, 0x0210f5e8, 0x020435a8):
            pass  # Visual/animation state notification, after native marker write.
        elif a == 0x021178fc:
            self.circle_calls += 1
            u.reg_write(UC_ARM_REG_R0, int(self.circle_ok))
        else:
            return super().hook(u, a, size, user)
        u.reg_write(UC_ARM_REG_PC, self.reg(UC_ARM_REG_LR))
    def held(self, yes):
        self.u.mem_write(0x0210dcb4, struct.pack('<H', int(yes)))

n = Flow()
n.held(True)
assert n.call(0x02117c68) == -1 and n.circle_calls == 0
n.held(False)
assert n.call(0x02117c68) == 3 and n.circle_calls == 1
print('PASS: circle state evaluates enclosure only AFTER pointer release, not while held.')

# Enclosure success delivers 0x23; the actor marks +0x118 through this function.
n.u.reg_write(UC_ARM_REG_R0, MON)
n.u.reg_write(UC_ARM_REG_R1, 1)
n.u.reg_write(UC_ARM_REG_SP, 0x023ff000)
n.u.reg_write(UC_ARM_REG_LR, STOP)
n.u.emu_start(0x0210f6d8, STOP, count=10000)
assert n.get(MON + 0x118) == 1
for i in range(3600):
    assert n.call(0x02118c8c) == -1
assert n.get(MON + 0x118) == 1
print('PASS: marked target survives 3600 idle rope-state updates; no separate waiting timeout.')

n.write(MON + 0x110, 0x02304000)
n.write(0x02304058, 100)
n.write(0x020c08a0, 1)
n.u.mem_write(0x020c0904, bytes([1]))
n.input_events = {0x69}
n.held(True)
assert n.call(0x02118c8c) == 2
assert n.call(0x02119084) == 3
n.input_events.clear()
print('PASS: retouch event 0x69 on the marked target starts pulling (state 1 -> 2 -> 3).')

for a in (0x02119128, 0x02119310, 0x0211949c):
    n.held(False)
    assert n.call(a) == 1 and n.sent[-1] == 0x12
    assert n.get(MON + 0x118) == 1
print('PASS: releasing any pulling state sends 0x12 and preserves the target marker.')
n.held(True)
n.input_events = {0x69}
n.write(OBJ + 0x30, 75)
n.write(OBJ + 0x34, 144)
n.write(OBJ + 0x38, 360)
n.write(OBJ + 0x40, 1200)
assert n.call(0x02118c8c) == 2
assert n.call(0x02119084) == 3
n.call(0x021191f8)
assert (n.get(OBJ + 0x30), n.get(OBJ + 0x34), n.get(OBJ + 0x40)) == (75, 360, 0)
n.input_events.clear()
print('PASS: retouch retains remaining durability, restores slack capacity, and resets fractional damage.')

n.write(0x0212e240, 1)
n.write(OBJ + 0x44, DEF)
for distance, brace, command in ((79,0,False),(80,0,True),(100,0,True),(160,0,True),(100,1,False)):
    n.sent.clear()
    c = dict(maximum=360,capacity=360,remaining=360,state=3,dx=distance*4096,dy=0,
        resistanceType=1,bracing=brace,damageRate=0,damageCarry=0)
    n.case(c)
    assert (0x11 in n.sent) == command
    if command:
        assert n.get(MON+0x784) == (distance-56)*4096 and n.get(MON+0x788) == 0
print('PASS: >=80px without bracing sends movement event 0x11 toward pointer minus 56px; bracing suppresses it.')

n.write(0x0212e240, 0)
n.u.mem_write(0x0210dcb0, struct.pack('<HH', 20, 0))
n.held(True)
n.write(OBJ+0x30,360); n.write(OBJ+0x34,360); n.write(OBJ+0x38,360)
for i in range(3600):
    assert n.call(0x02119128) == -1 and n.get(OBJ+0x30) == 360
print('PASS: native held-slack state survives 3600 updates with full durability and no deadline.')

# Execute native normalized movement scaling (mode=2) through vector addition.
# Terrain collision below 0x021115FC is intentionally left to ProjectZ navigation.
n.u.reg_write(UC_ARM_REG_SP, 0x023fe000)
n.u.reg_write(UC_ARM_REG_R4, 0x02305000)
n.u.reg_write(UC_ARM_REG_R5, 2)
n.write(0x02305060,4096);n.write(0x02305064,0);n.write(0x02305068,0)
n.write(0x023fe03c,0);n.write(0x023fe040,0);n.write(0x023fe044,0)
n.u.emu_start(0x0211149c,0x021115fc,count=10000)
assert n.get(0x023fe03c) == 3*4096 and n.get(0x023fe040) == 0
print('PASS: original pull movement mode advances 3 native pixels per update before terrain checks.')

# The exhausted AI state is 11 (table 0x0212CF48 + 11*32).
# Its update still executes movement mode 2 when the pull command flag is set.
n.write(OBJ+0x84,1); n.write(OBJ+0x30,MON); n.write(MON+0x4e8,0)
n.movement_modes.clear()
n.call(0x02115474)
assert n.movement_modes == [2]
print('PASS: exhausted AI state still executes pull movement mode 2; HP zero is not a movement lock.')

# Native hand tool sends collection event on target press (0x69), without
# a hold-duration gate. The actor readiness flag, not stylus release, selects it.
n.write(OBJ+0x118,0); n.write(OBJ+0x104,0)
n.write(0x020ff014,0x02306000); n.write(0x02306004,0)
n.input_events={0x69}; n.held(True)
for ready,event in ((0,0x21),(1,0x16)):
    n.write(MON+0x4f8,ready); n.direct_sent.clear()
    n.call(0x02116fd8)
    assert event in n.direct_sent
print('PASS: hand press dispatches collect event 0x16 for ready targets, otherwise disturbance event 0x21; no hold timer.')

n.lookup_ids.clear(); n.direct_sent.clear(); n.broadcasts.clear()
n.u.reg_write(UC_ARM_REG_SP,0x023fe000); n.u.reg_write(UC_ARM_REG_R4,OBJ); n.u.reg_write(UC_ARM_REG_R9,3)
for i,index in enumerate((2,5,7)): n.write(0x023fe004+i*4,index)
n.u.emu_start(0x02117ef4,0x02117fd8,count=10000)
assert n.lookup_ids == [2,5,7] and n.direct_sent == [0x23]*3
print('PASS: native enclosure success marks every queried target (three target IDs), not only the nearest one.')
assert n.broadcasts == [0x10]*3 and n.get(0x0212e2c4) == 2
n.broadcasts.clear()
n.u.reg_write(UC_ARM_REG_SP, 0x023fe000)
n.u.reg_write(UC_ARM_REG_R4, OBJ)
n.u.emu_start(0x02117ec0, 0x02117fd8, count=10000)
assert n.broadcasts == [0x10] and n.get(0x0212e2c4) == 1
print('PASS: both successful and empty closed loops broadcast disturbance 0x10 with distinct strengths.')

n.u.reg_write(UC_ARM_REG_R4,OBJ); n.write(OBJ+0x58,1)
n.write(0x023fe048,3*4096); n.write(0x023fe04c,-3*4096)
n.u.emu_start(0x021115a4,0x021115d0,count=10000)
assert n.get(0x023fe048)==6144 and n.get(0x023fe04c)==-6144
print('PASS: native resistance flag halves fleeing displacement, including fractional positive and negative components.')

n = Flow()
n.write(OBJ + 0x30, MON)
n.write(OBJ + 0x34, DEF)
n.write(OBJ + 0x40, POS)
for strength, resting, limit, state in ((2, 0, 256, 7), (2, 1, 80, 3), (1, 0, 80, 3), (1, 1, 40, 2)):
    n.write(0x0212e2c4, strength)
    n.write(MON + 0x10c, resting)
    for distance, expected in ((limit - 1, state), (limit, -1)):
        n.write(POS + 0x24, distance * 4096)
        assert n.call(0x02111ad4) == expected
print('PASS: successful loop disturbance reaches <256px awake / <80px resting; empty loop reaches <80px awake / <40px resting.')

for marked in (0, 1):
    n.write(OBJ + 0x1d4, 0)
    n.write(MON + 0x118, marked)
    n.write(MON + 0x4e8, 0)
    n.write(MON + 0x4ec, 100)
    n.write(DEF + 0x58, 100)
    assert n.call(0x02115400) == 0 and n.get(MON + 0x4f8) == 1
    for tick in range(1, 3611):
        n.call(0x0211097c)
        if tick in (360, 361, 3609, 3610):
            assert n.get(MON + 0x4e8) == 5 * (tick // 361)
            assert n.call(0x02114e38) == (1 if tick == 3610 else -1)
    n.call(0x02115450)
    assert n.get(MON + 0x4f8) == 0
print('PASS: 100-HP exhausted actor heals 5 HP per 361 ticks and exits the ready state at 50 HP; the rope marker does not block this recovery.')
