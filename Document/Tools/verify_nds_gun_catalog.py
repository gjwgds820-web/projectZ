"""Verify the native YDIK gun catalog against ProjectZ's 12 enum slots.
Static ROM data validation; this does not emulate firing or certify effect durations.
No ROM bytes are saved, only interpreted catalog values and source addresses.
"""
import argparse,hashlib,json,pathlib,re,struct
p=argparse.ArgumentParser()
p.add_argument("rom",type=pathlib.Path)
p.add_argument("--output",type=pathlib.Path,required=True)
args=p.parse_args()
raw=args.rom.read_bytes()
sha=hashlib.sha256(raw).hexdigest()
assert sha=="2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234","Unsupported ROM revision"
off,entry,base,size=struct.unpack_from("<4I",raw,0x20)
arm9=raw[off:off+size]
fat=struct.unpack_from("<I",raw,0x48)[0]
start,end=struct.unpack_from("<II",raw,fat+6433*8)
texts=raw[start:end].split(b"<>\n")[2:]
names=["HandAlpha","HandBeta","RapidAlpha","RapidBeta","SleepAlpha","SleepBeta","StunAlpha","StunBeta","ScatterAlpha","ScatterBeta","StunScatterAlpha","StunScatterBeta"]
rows=[]
for i,name in enumerate(names):
    at=0x020C90CC+i*16
    asset,mode,power,effect,reserved,title,description=struct.unpack_from("<IBBBBII",arm9,at-base)
    family=i//2
    expected_mode=1 if family==1 else 2 if family in (4,5) else 0
    expected_effect=1 if family==2 else 2 if family in (3,5) else 0
    assert (mode,power,effect,reserved,title,description)==(expected_mode,1+i%2,expected_effect,0,350+i,396+i)
    asset_name=arm9[asset-base:].split(b"\0",1)[0].decode("ascii")
    rows.append(dict(id=i,projectZName=name,address=hex(at),mode=mode,powerFactor=power,effect=effect,
        titleTextId=title,descriptionTextId=description,displayName=texts[title].decode("utf-16le"),assetName=asset_name))
args.output.parent.mkdir(parents=True,exist_ok=True)
args.output.write_text(json.dumps(dict(romSha256=sha,scope="static catalog data only; firing and hit handlers not executed",tableAddress="0x020C90CC",rowSize=16,rows=rows),ensure_ascii=False,indent=2),encoding="utf-8")
print("PASS: 12 native gun slots, firing families, power factors, status classes and text IDs match ProjectZ enum order.")
print("Report:",args.output)
