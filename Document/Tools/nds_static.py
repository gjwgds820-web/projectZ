"""Read the supplied YDIK image and inspect its uncompressed ARM sections offline.
No dependencies, network calls, or ROM bytes written under the repository.
LLVM ELF intermediates are created only in a private temporary directory.
"""
from dataclasses import dataclass
import argparse
import hashlib
from pathlib import Path
import struct
import subprocess
import tempfile

EXPECTED_SHA256 = '2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234'
DEFAULT_OBJDUMP = Path('C:/Program Files/Unity/Hub/Editor/6000.3.11f1/Editor/Data/PlaybackEngines/AndroidPlayer/NDK/toolchains/llvm/prebuilt/windows-x86_64/bin/llvm-objdump.exe')

@dataclass(frozen=True)
class Section:
    address: int
    data: bytes
    name: str

class NdsRom:
    def __init__(self, filename):
        self.path = Path(filename)
        self.raw = self.path.read_bytes()
        self.sha256 = hashlib.sha256(self.raw).hexdigest()
        if self.sha256 != EXPECTED_SHA256:
            raise ValueError('Unsupported ROM hash; addresses are specific to the supplied YDIK image')
        self.arm9 = Section(self.header32(0x28), self.slice(self.header32(0x20), self.header32(0x2c)), 'arm9')
        self.fat_offset = self.header32(0x48)
        self.fat_size = self.header32(0x4c)
        self.overlays = {}
        start, length = self.header32(0x50), self.header32(0x54)
        if length % 32:
            raise ValueError('Malformed overlay table')
        self.overlay_flags = {}
        for offset in range(start, start+length, 32):
            identifier, address, size, bss, init_start, init_end, file_id, flags = struct.unpack('<8I', self.slice(offset, 32))
            self.overlay_flags[identifier] = flags
            data = self.file_by_id(file_id)
            # Both the ARM9 and inspected overlay0 of this exact image are raw.
            # Refuse compressed overlays rather than silently interpreting BLZ bytes.
            if flags >> 24 & 1:
                continue
            if len(data) < size:
                raise ValueError('Truncated uncompressed overlay')
            self.overlays[identifier] = Section(address, data[:size], 'overlay'+str(identifier))
        self.sections = [self.arm9] + list(self.overlays.values())
        self.file_paths = self._filenames()

    def header32(self, offset):
        return struct.unpack_from('<I', self.raw, offset)[0]

    def slice(self, offset, length):
        if offset < 0 or length < 0 or offset + length > len(self.raw):
            raise ValueError('ROM file range outside supplied image')
        return self.raw[offset:offset+length]

    def file_by_id(self, identifier):
        if identifier < 0 or (identifier+1)*8 > self.fat_size:
            raise ValueError('Invalid file id')
        start, end = struct.unpack('<II', self.slice(self.fat_offset+identifier*8,8))
        return self.slice(start,end-start)

    def _filenames(self):
        base, size = self.header32(0x40), self.header32(0x44)
        fnt = self.slice(base,size)
        count = struct.unpack_from('<H',fnt,6)[0]
        result, visited = {}, set()
        def visit(identifier, prefix):
            index = identifier & 0xfff
            if index >= count or index in visited:
                raise ValueError('Invalid filename directory tree')
            visited.add(index)
            position, file_id, parent = struct.unpack_from('<IHH',fnt,index*8)
            while True:
                length = fnt[position]; position += 1
                if length == 0: break
                name = fnt[position:position+(length&0x7f)].decode('ascii')
                position += length & 0x7f
                if length & 0x80:
                    child = struct.unpack_from('<H',fnt,position)[0]; position += 2
                    visit(child,prefix+name+'/')
                else:
                    result[prefix+name] = file_id
                    file_id += 1
        visit(0xf000,'')
        return result

    def file(self, name):
        return self.file_by_id(self.file_paths[name])

    def read(self, address, size, overlay=0):
        sections = [self.overlays[overlay]] if overlay in self.overlays else []
        sections.append(self.arm9)
        for section in sections:
            offset = address-section.address
            if offset >= 0 and offset+size <= len(section.data):
                return section.data[offset:offset+size]
        raise ValueError('Address outside inspected ROM-backed sections: '+hex(address))

    def u8(self,address): return self.read(address,1)[0]
    def u16(self,address): return struct.unpack('<H',self.read(address,2))[0]
    def u32(self,address): return struct.unpack('<I',self.read(address,4))[0]

    def disassemble(self,start,end,tool=DEFAULT_OBJDUMP):
        if start%4 or end%4 or end <= start:
            raise ValueError('ARM instruction range must be aligned and nonempty')
        payload = self.read(start,end-start)
        with tempfile.TemporaryDirectory(prefix='ProjectZ_NdsDisasm_') as folder:
            directory = Path(folder).resolve()
            if not directory.is_relative_to(Path(tempfile.gettempdir()).resolve()):
                raise ValueError('Temporary directory outside configured temporary root')
            binary = directory/'range.elf'
            binary.write_bytes(_elf32(payload,start))
            run = subprocess.run([str(tool),'-d','--no-show-raw-insn','--triple=armv6-none-eabi','--mcpu=arm1136jf-s',str(binary)],
                                 capture_output=True,text=True,encoding='utf-8',errors='replace',timeout=20)
            if run.returncode:
                raise RuntimeError(run.stderr or run.stdout)
            return run.stdout

def _elf32(payload,address):
    names = b'\0.text\0.shstrtab\0'
    names_offset = 52+len(payload)
    section_offset = (names_offset+len(names)+3)&~3
    ident = b'\x7fELF'+bytes([1,1,1,0])+bytes(8)
    header = struct.pack('<16sHHIIIIIHHHHHH',ident,2,40,1,address,0,section_offset,0x05000000,52,0,0,40,3,2)
    body = header+payload+names
    body += bytes(section_offset-len(body))
    body += bytes(40)
    body += struct.pack('<10I',1,1,6,address,52,len(payload),0,0,4,0)
    body += struct.pack('<10I',7,3,0,0,names_offset,len(names),0,0,1,0)
    return body

if __name__ == '__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('rom',type=Path)
    parser.add_argument('--start',type=lambda x:int(x,0))
    parser.add_argument('--end',type=lambda x:int(x,0))
    parser.add_argument('--words',action='store_true')
    args=parser.parse_args()
    image=NdsRom(args.rom)
    if args.start is None:
        print('SHA-256:',image.sha256)
        print('ARM9:',hex(image.arm9.address),len(image.arm9.data))
        print('Overlay0:',hex(image.overlays[0].address),len(image.overlays[0].data),'flags',hex(image.overlay_flags[0]))
        print('Filesystem paths:',len(image.file_paths))
    elif args.words:
        for address in range(args.start,args.end,4): print(f'{address:08x}: {image.u32(address):08x}')
    else:
        print(image.disassemble(args.start,args.end))