"""Read selected text records from a user-supplied, hash-verified Korean YDIK ROM."""
import argparse
import hashlib
import pathlib
import struct
import sys

sys.stdout.reconfigure(encoding="utf-8")

p = argparse.ArgumentParser()
p.add_argument("rom", type=pathlib.Path)
p.add_argument("--file-id", type=int, required=True)
p.add_argument("--indices", default="", help="Comma separated indices or inclusive START-END ranges")
p.add_argument("--contains", action="append", default=[], help="Print records containing any supplied literal text")
args = p.parse_args()
data = args.rom.read_bytes()
digest = hashlib.sha256(data).hexdigest()
assert digest == "2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234", digest
fat = struct.unpack_from("<I", data, 0x48)[0]
start, end = struct.unpack_from("<II", data, fat + args.file_id * 8)
records = data[start:end].split(b"<>\n")[2:]
print("ROM SHA-256:", digest)
print("File ID:", args.file_id, "records:", len(records))
for selection in filter(None, args.indices.split(",")):
    bounds = selection.split("-")
    first = int(bounds[0])
    last = int(bounds[-1])
    for index in range(first, last + 1):
        print(str(index) + ": " + records[index].decode("utf-16le").replace("\n", "\\n"))
if args.contains:
    for index, record in enumerate(records):
        try:
            text = record.decode("utf-16le")
        except UnicodeDecodeError:
            continue
        if any(term in text for term in args.contains):
            print(str(index) + ": " + text.replace("\n", "\\n"))
