"""Plants of plan-bbe06b, D4 and T7. Each row: a patch, a filter, and the colour it must give (expect).
base-*, tip-*: the source scans, which read the source when they run, so nothing is built. caught-*: ordinary tests on the
built tip, which must be red when the same use is lost."""
import json,subprocess,sys,re
src,ctl,key=sys.argv[1:]; L=json.load(open(ctl+'/plants/'+key+'.json'))
def sh(*a): return subprocess.run(a,cwd=src,capture_output=True,text=True)
def test(f):
    p=sh('dotnet','test','src/Sharpy.Compiler.Tests','--no-build','--filter',f,'--logger','console;verbosity=normal')
    o=p.stdout+p.stderr; failed=re.findall(r'^\s+Failed (\S.*?) \[',o,re.M); passed=re.search(r'Passed: (\d+)',o)
    i=o.find('Error Message:'); return failed,(int(passed.group(1)) if passed else 0),(o[i:i+700] if i>=0 else o[-600:])
def build():
    p=sh('dotnet','build','src/Sharpy.Compiler.Tests','--nologo','-v','q'); return p.returncode==0,(p.stdout+p.stderr)[-1500:]
bad=0
for flt in sorted({x['filter'] for x in L}):
    f,p,m=test(flt); print('CONTROL',key,'failed',f,'passed',p,flush=True)
    if f or not p: bad+=1; print(m)
for x in L:
    a=sh('git','apply','--recount',ctl+'/plants/'+x['patch'])
    if a.returncode: print('NOAPPLY',x['patch'],a.stderr); bad+=1; continue
    ok,log=build() if x.get('build') else (True,'')
    f,p,m=test(x['filter']) if ok else ([],0,log)
    got='nobuild' if not ok else 'red' if f else 'green' if p else 'notests'
    subprocess.run(['git','checkout','-q','.'],cwd=src,check=True)
    bad+=got!=x['expect']
    print('PLANT','ok ' if got==x['expect'] else 'BAD',key,x['id'],'expect',x['expect'],'got',got,'failed',len(f),'passed',p,json.dumps(f[:6]),flush=True)
    if got=='red' or got!=x['expect']: print(m,flush=True)
print('DONE',key,'rows',len(L),'bad',bad)
sys.exit(bad>0)
