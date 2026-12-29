import json,subprocess,sys,os,re
src,ctl,key=sys.argv[1:]; L=json.load(open(ctl+'/plants/'+key+'.json'))
def test(f):
    p=subprocess.run(['dotnet','test','src/Sharpy.Compiler.Tests','--no-build','--filter',f,'--logger','console;verbosity=normal'],cwd=src,capture_output=True,text=True)
    o=p.stdout+p.stderr; failed=re.findall(r'^\s+Failed (\S+)',o,re.M); passed=re.search(r'Passed: (\d+)',o)
    i=o.find('Error Message:'); return failed,(int(passed.group(1)) if passed else 0),(o[i:i+1500] if i>=0 else o[-600:])
fs=sorted({x['filter'] for x in L})
f,p,m=test('|'.join(fs)); bad=len(f)
print('CONTROL',key,'failed',f,'passed',p,flush=True)
if f: print(m)
for x in L:
    a=subprocess.run(['git','apply','--recount',ctl+'/plants/'+x['patch']],cwd=src,capture_output=True,text=True)
    if a.returncode: print('NOAPPLY',x['patch'],a.stderr); bad+=1; continue
    f,p,m=test(x['filter']); subprocess.run(['git','checkout','-q','.'],cwd=src,check=True)
    print('PLANT',json.dumps(dict(x,key=key,failed=f,passed=p,msg=m)),flush=True)
print('DONE',key,'rows',len(L),'bad',bad)
sys.exit(bad>0)
