"""Compare actual production touch-reaction helper with independently executed original ARM."""
from pathlib import Path
import sys,json,tempfile,subprocess,hashlib,datetime,os
sys.path.insert(0,str(Path(__file__).resolve().parent))
from validate_nds_fatigue import managed
root=Path(__file__).resolve().parents[2]
unity=Path(os.environ.get('ProgramFiles','C:/Program Files'))/'Unity/Hub/Editor/6000.3.11f1/Editor/Data'
runtime=max((unity/'NetCoreRuntime/shared/Microsoft.NETCore.App').iterdir(),key=lambda p:tuple(map(int,p.name.split('.'))))
with tempfile.TemporaryDirectory(prefix='ProjectZ_TouchReaction_') as scratch:
 folder=Path(scratch);assembly=folder/'TouchReaction.dll'
 (folder/'TouchReaction.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'net6.0','framework':{'name':'Microsoft.NETCore.App','version':runtime.name}}}))
 files=[root/'Client/Assets/ProjectZ/Scripts/Hunting/Simulation/NdsTouchReaction.cs',root/'Document/Tools/NdsTouchReactionStandaloneValidation.cs']
 args=['/nostdlib+','/target:exe','/langversion:latest','/nologo','/utf8output','/out:"'+str(assembly)+'"']+['/r:"'+str(p)+'"' for p in runtime.glob('*.dll') if managed(p)]+['"'+str(p)+'"' for p in files]
 rsp=folder/'compile.rsp';rsp.write_text('\n'.join(args));dotnet=unity/'NetCoreRuntime/dotnet.exe'
 run=subprocess.run([str(dotnet),str(unity/'DotNetSdkRoslyn/csc.dll'),'@'+str(rsp)],capture_output=True,text=True)
 text='UTC '+datetime.datetime.now(datetime.timezone.utc).isoformat()+'\n'+run.stdout+run.stderr
 if run.returncode==0:
  run=subprocess.run([str(dotnet),str(assembly),str(root/'Document/Validation/NdsTouchReaction_2026-11-26.json')],capture_output=True,text=True);text+=run.stdout+run.stderr
 for path in files:text+=str(path.relative_to(root))+' SHA256 '+hashlib.sha256(path.read_bytes()).hexdigest()+'\n'
 (root/'Document/Validation/NdsTouchReaction_Standalone_Validation.txt').write_text(text,encoding='utf-8');print(text);sys.exit(run.returncode)
