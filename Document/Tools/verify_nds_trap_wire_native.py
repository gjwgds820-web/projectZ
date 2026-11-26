"""Static original-ROM guards for mine, capture trap and wire state rules.
Offline and dependency-free; this is NOT ARM execution or Unity play evidence.
No copyrighted ROM bytes or extracted assets are written to the repository.
"""
import argparse
import json
import struct
from pathlib import Path
import sys
sys.path.insert(0,str(Path(__file__).resolve().parent))
from nds_static import NdsRom

# Independently transcribed after disassembling the original YDIK ARM instructions.
INSTRUCTIONS = {
    0x02127c50:0xe3a0000a, 0x02127c54:0xe3a010f8,
    0x02128614:0xe350000a, 0x02128618:0xa8bd8ff8,
    0x02128050:0xe3a00003, 0x02128054:0xe58400f4,
    0x02128080:0xe3a00006, 0x02128084:0xe58400f4,
    0x021280a4:0xe1c921b0, 0x021280ac:0xe1d901b0,
    0x021280b0:0xe2800001, 0x021280b4:0xe1c901b0,
    0x021280bc:0xe3500000, 0x021280c0:0x0a000013,
    0x021280d0:0xe58400f4, 0x021280d8:0xe3a00002,
    0x0212810c:0xe3a01035, 0x02128110:0xebfcf608,
    0x021289e8:0xe3540003,
    0x02128a00:0xe151000c, 0x02128a04:0xda00000d,
    0x02128a0c:0xe151000c, 0x02128a10:0xaa00000a,
    0x02128a1c:0xe152000c, 0x02128a20:0xda000006,
    0x02128a28:0xe152000c, 0x02128a2c:0xaa000003,
    0x02128a30:0xe3a00004, 0x02128a34:0xe58300f4,
    0x02128dcc:0xe151000c, 0x02128dd0:0x9a000012,
    0x02128dd8:0xe151000c, 0x02128ddc:0x2a00000f,
    0x02128de8:0xe1520001, 0x02128dec:0x9a00000b,
    0x02128df4:0xe1520001, 0x02128df8:0x2a000008,
    0x02128e10:0xe580304c, 0x02128e18:0xe3e00001,
    0x02129090:0xe3e00000,
    0x02116120:0xe3500004, 0x02116134:0xe3a01001,
    0x02116138:0xe58014f8, 0x0211615c:0xe3a01016,
    0x0211616c:0x13a0000c, 0x021155d4:0xeb004e13,
    0x021170fc:0xe3a01016, 0x02117100:0xebfcb10a,
    0x02127430:0xe3a00f96, 0x021274c8:0xe2500001,
    0x021274d0:0x43a00000, 0x021274e0:0xe3540002,
    0x02111950:0xe3a0100d, 0x02111978:0xe3a01001,
    0x0211580c:0xeb004502, 0x02115818:0x03a00001,
}

def branch_destination(address, word):
    assert word & 0x0e000000 == 0x0a000000
    delta=word & 0xffffff
    if delta & 0x800000: delta-=0x1000000
    return address+8+delta*4

def run(rom_path, output):
    rom=NdsRom(rom_path)
    for address,expected in INSTRUCTIONS.items():
        actual=rom.u32(address)
        assert actual==expected, f'Original instruction changed at {address:#x}: {actual:#x}'
    # Mine armed state 3 has no tick/expiry handler; contact selects state4.
    assert branch_destination(0x02128018,rom.u32(0x02128018))==0x021285b0
    assert branch_destination(0x02128110,rom.u32(0x02128110))==0x02065938
    # Single capture controller's only placement transition is state0.
    expected_fsm=(
        (0x02128e38,0x0212906c,0x02129080,0x02129088),
        (0x02129090,0x02129098,0x021290c0,0x021290c8),
        (0x021290d0,0x02129124,0x021291b4,0x021291bc),
    )
    for state,row in enumerate(expected_fsm):
        assert tuple(rom.u32(0x0212dee8+state*32+i*8) for i in range(4))==row
    # Native damage arrays, indexed by max(0, resistance-1).
    mine_damage=[list(rom.read(0x020c93f7+20*i,3)) for i in range(2)]
    assert mine_damage==[[50,30,10],[70,40,10]]
    wire_lengths=[rom.u16(0x020c949c+24*i) for i in range(6)]
    assert wire_lengths==[64,128,64,128,64,128]
    magnet=[list(rom.read(0x020c949f+24*i,3)) for i in (2,3)]
    spark=[list(rom.read(0x020c94a2+24*i,3)) for i in (4,5)]
    assert magnet==[[27,0,0],[27,0,0]]
    assert spark==[[20,10,0],[20,10,0]]
    # Native initialization selects animation0 (0x02046D1C), whose first frame
    # supplies the current NCER cell. Native getters use its signed bbox extents.
    sprite_bounds={}
    expected_half={'smallmine':[16,8],'hugemine':[16,12],'digicach':[16,12],'digiprison':[28,16]}
    assert rom.u32(0x02046d1c)==0xe3a01000
    for name,expected in expected_half.items():
        anim=rom.file('common/e002_hunt_'+name+'.nanr')
        cells=rom.file('common/e002_hunt_'+name+'.ncer')
        assert anim[:4]==b'RNAN' and cells[:4]==b'RECN'
        bank=0x18
        _,_,seqoff,frameoff,contentoff=struct.unpack_from('<HHIII',anim,bank)
        first_frame_offset=struct.unpack_from('<I',anim,bank+seqoff+12)[0]
        content_offset=struct.unpack_from('<I',anim,bank+frameoff+first_frame_offset)[0]
        cell=struct.unpack_from('<H',anim,bank+contentoff+content_offset)[0]
        assert cell==0 and struct.unpack_from('<H',cells,bank+2)[0]&1
        cell_table=bank+struct.unpack_from('<I',cells,bank+4)[0]
        maxx,maxy,minx,miny=struct.unpack_from('<hhhh',cells,cell_table+cell*16+8)
        half=[(maxx-minx)//2,(maxy-miny)//2]
        assert half==expected
        sprite_bounds[name]={'cell':cell,'bbox':[minx,miny,maxx,maxy],'contact_half_extent':half}
    report={
        'rom_sha256':rom.sha256,
        'scope':'Static original instruction/table validation; no ARM execution, no Unity play validation.',
        'instruction_guards':len(INSTRUCTIONS),
        'sprite_metadata_bounds':sprite_bounds,
        'mine':{'slots':10,'slot_stride':248,'armed_expiry':None,
            'contact':'strict sprite AABB against animal point','states':'3 -> contact4 -> update6 -> update7/event53',
            'single_contact_to_event_updates':2,'damage_event':53,'damage_payload_kind':2,
            'damage_radius':96,'damage_percent':mine_damage,
            'damage_formula':'floor(maxHp/100)*percentage','counter':'shared controller u16+0x10'},
        'capture_trap':{'installation_slots':1,'active_placement':'ignored; no stock consumption',
            'render_part_counts':[2,4],'armed_expiry':None,'held_expiry':None,
            'contact':'strict sprite AABB against animal point; first ID claims trap',
            'claim_return':-2,'animal_state':16,'center_speed_native_pixels_per_update':1,'center_arrival_distance_squared_lt':4,
            'center_arrival_flag':'creature+0x4F8=1, independent of HP',
            'hand_event':22,'collect_state':12,'collect_removes_trap':True},
        'wire':{'slots':2,'minimum_length_exclusive':32,'maximum_lengths':wire_lengths,
            'active_countdown_initial':600,'expire_when':'countdown < 0','active_update_lifetime':601,
            'magnet_table':magnet,'spark_damage_percent':spark,
            'magnet_resistance_0_1_2':'state13 while any active wire exists, or until an interrupting event',
            'magnet_resistance_3':'immune',
            'magnet_table_semantics':'sprite direction toggle period in seconds; not a release timeout',
            'third_wire':'previous oldest slot erased on new stroke start, before validation'},
        'unresolved':[
            '3D mapping of confirmed native mine/trap sprite rectangles',
            'Complete active-wire and other simultaneous event priority in Unity adaptation',
            'All wire geometry edge cases and full damage/effect handler execution',
            'Native raw saved inventory values are save-dependent; common stock5 is not original evidence',
            'Table mine+4 (15/45), mine+6 (32/64), trap+4..6 semantics are not established by this trace',
            'Full ROM play comparison and the fixed planner rubric remain separate requirements',
        ],
    }
    output.parent.mkdir(parents=True,exist_ok=True)
    output.write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
    print(f'PASS: {len(INSTRUCTIONS)} original instruction guards, 3 capture states, 6 wire lengths and damage arrays; 4 sprite contact rectangles.')
    print('Scope: static original-ROM evidence only; no gameplay parity score implied.')

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('rom',type=Path)
    p.add_argument('--output',type=Path,default=Path(__file__).resolve().parents[1]/'Validation/Nds_Trap_Wire_Native_2026-11-26.json')
    args=p.parse_args();run(args.rom,args.output)