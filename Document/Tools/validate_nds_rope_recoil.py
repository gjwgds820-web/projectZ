"""Compile production NdsRopeRecoil and compare original ARM planar recoil frame traces."""
from pathlib import Path
import sys,json,tempfile,subprocess,hashlib,datetime,os
sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_nds_fatigue import managed
root=Path(__file__).resolve().parents[2]
unity=Path(os.environ.get('ProgramFiles','C:/Program Files'))/'Unity/Hub/Editor/6000.3.11f1/Editor/Data'
runtime=max((unity/'NetCoreRuntime/shared/Microsoft.NETCore.App').iterdir(),key=lambda p:tuple(map(int,p.name.split('.'))))
folder=Path(tempfile.mkdtemp(prefix='ProjectZ_RopeRecoil_'));assembly=folder/'RopeRecoil.dll'
(folder/'RopeRecoil.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'net6.0','framework':{'name':'Microsoft.NETCore.App','version':runtime.name}}}))
files=[root/'Client/Assets/ProjectZ/Scripts/Hunting/Simulation/NdsRopeRecoil.cs',root/'Document/Tools/NdsRopeRecoilStandaloneValidation.cs']
args=['/nostdlib+','/target:exe','/langversion:latest','/nologo','/utf8output','/out:"'+str(assembly)+'"']+['/r:"'+str(p)+'"' for p in runtime.glob('*.dll') if managed(p)]+['"'+str(p)+'"' for p in files]
rsp=folder/'compile.rsp';rsp.write_text('\n'.join(args))
dotnet=unity/'NetCoreRuntime/dotnet.exe';r=subprocess.run([str(dotnet),str(unity/'DotNetSdkRoslyn/csc.dll'),'@'+str(rsp)],capture_output=True,text=True,encoding="utf-8",errors="replace")
text='UTC '+datetime.datetime.now(datetime.timezone.utc).isoformat()+'\n'+r.stdout+r.stderr
oracle=root/'Document/Validation/NdsRopeReleaseRecovery_2026-11-26.json'
if r.returncode==0:
 r=subprocess.run([str(dotnet),str(assembly),str(oracle)],capture_output=True,text=True,encoding="utf-8",errors="replace");text+=r.stdout+r.stderr
for p in files+[oracle]:text+=str(p.relative_to(root))+' SHA256 '+hashlib.sha256(p.read_bytes()).hexdigest()+'\n'
(root/'Document/Validation/NdsRopeRecoil_Standalone_Validation.txt').write_text(text,encoding='utf-8');print(text);sys.exit(r.returncode)
