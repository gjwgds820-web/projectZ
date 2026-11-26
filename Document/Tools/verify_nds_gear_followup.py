"""Verify narrow gun-cadence and flash facts from the supplied YDIK ROM.
Static instruction/table inspection only; not full native handler execution.
"""
import argparse, json
from pathlib import Path
from nds_static import NdsRom


def run(rom_path, output):
    rom=NdsRom(rom_path)
    # ldr r1,[r9,#0x38]; cmp r1,#0; subgt r0,r1,#1; strgt r0,[r9,#0x38]; bgt return
    expected=[0xe5991038,0xe3510000,0xc2410001,0xc5890038]
    actual=[rom.u32(0x02125cd0+4*i) for i in range(4)]
    assert actual==expected, 'Native shared decrement-and-return gate differs'
    branch=rom.u32(0x02125ce0)
    assert branch>>24==0xca, 'Positive countdown must branch out of the handler'
    destination=0x02125ce0+8+((branch&0xffffff)-(0x1000000 if branch&0x800000 else 0))*4
    assert destination==0x02125f58
    for address,ticks in [(0x02125d48,60),(0x02125d58,30),(0x02125d64,5)]:
        opcode=rom.u32(address)
        assert opcode&0x0fffff00==0x03a00000 and opcode&255==ticks, 'Unexpected timer value'
    for address in (0x02125d4c,0x02125d5c,0x02125d68):
        assert rom.u32(address)&0x0fffffff==0x05890038, 'Timer writes must share object+0x38'
    assert rom.u32(0x02125d8c)==0xe3520000, 'Ammunition check must follow timer writes'
    flash=list(rom.read(0x020c9230+3*20,3))
    assert flash==[70,0,0]
    assert rom.u32(0x0211237c)==0xe3a01014 # bound20
    assert rom.u32(0x02112384)==0xe280100a # +10 =>10..29
    output.parent.mkdir(parents=True,exist_ok=True)
    report={'rom_sha256':rom.sha256,'scope':'static instruction/table checks; not native handler execution',
        'gun_shared_counter_offset':'0x38','handler':'0x02125CC4','decrement_returns_even_at_zero':True,
        'counter_initializers':[30,5,60],'earliest_repeat_handler_updates':[31,6,61],
        'empty_ammunition_starts_timer':True,'flash_table':[70,0,0],
        'flash_class_mapping':'0/1 first column; 2 second; 3 third','flash_seconds':[10,29],
        'unresolved':['gun visual pool availability and native scatter payload byte2','global RNG equivalence','3D targeting and native full-game timing']}
    output.write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
    print('PASS: original shared gun countdown/return, timer-before-ammo, flash table and duration instructions.')
    print('Scope: static ROM checks; no Unity or ARM handler execution.')

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('rom',type=Path)
    p.add_argument('--output',type=Path,default=Path(__file__).resolve().parents[1]/'Validation/Nds_Gear_Followup_2026-11-26.json')
    args=p.parse_args();run(args.rom,args.output)
