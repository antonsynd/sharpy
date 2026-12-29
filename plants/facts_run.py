import subprocess,sys,os,re,json,time
src,ids,deep=sys.argv[1],sys.argv[2].split(),sys.argv[3]!='near'; T=os.environ['RUNNER_TEMP']; t0=time.time()
def test(proj,f,plant=None,extra=None):
    e=dict(os.environ,**(extra or {})); e.pop('SXD_PLANT',None)
    if plant: e['SXD_PLANT']=plant
    try: p=subprocess.run(['dotnet','test','src/'+proj,'--no-build','--filter',f,'--logger','console;verbosity=normal'],cwd=src,capture_output=True,text=True,env=e,timeout=5400)
    except subprocess.TimeoutExpired: return ['TIMEOUT'],0
    o=p.stdout+p.stderr; m=re.search(r'Passed: (\d+)',o)
    if not m: print('NOSUMMARY',plant,o[-1500:],flush=True)
    return sorted(set(re.findall(r'^\s+Failed (\S+)',o,re.M))),int(m[1]) if m else -1
N='FullyQualifiedName~'
MIRROR='SymbolFactMirrorConformanceTests'
NEAR='|'.join(N+x for x in(MIRROR,'ModuleLoader','NameResolver','ImportResolver','ImportSymbolResolution','ImportedStub','MemberSymbolPosition','SymbolSerializer','BacktickEscape','InterfaceMemberNameMatrix','ModuleMemberImportAccess','N6EscapedIdentity','ParameterSymbolMap','SymbolTableMerge'))
if sys.argv[3]=='groupcalls': NEAR='|'.join(N+x for x in 'Tests.Semantic.NameResolver ImportRedirect MemberEnclosingTypeCollision NestedDeclarationMatrix TypeResolverTests InheritanceResolver ConstEligib CodeGenInfoComputerTests ModuleMemberImportAccess DeclarationKind N6EscapedIdentity N6LookupCensus BinderSiteRoster DispatchSiteInventory DiagnosticCodeEmissionSite'.split())
SUITE='Category!=Benchmark&FullyQualifiedName!~EmittedCodeIdentityTests'
def rec(out,plant=None,base=None,flt=None):
    x={'SHARPY_EMIT_IDENTITY_OUT':f'{T}/{out}','SHARPY_EMIT_IDENTITY_LEGS':'wrong,probes,c,d,lsp,shapes'}
    if flt: x['SHARPY_EMIT_IDENTITY_FILTER']=flt
    if base: x.update(SHARPY_EMIT_IDENTITY_BASE=f'{T}/{base}',SHARPY_EMIT_IDENTITY_PARTIAL='1')
    subprocess.run(['rm','-rf',f'{T}/{out}']); f,p=test('Sharpy.Compiler.Tests','FullyQualifiedName~.EmittedCodeIdentityTests.Record_',plant,x)
    try:
        s=open(f'{T}/{out}/summary.txt').readline().strip(); c=open(f'{T}/{out}/compare.txt').read() if base else ''
        return s+' | '+','.join(re.findall(r'^(?:channel|differs)[^\n]{0,80}',c,re.M)[:8])
    except OSError as x: return f'no record {f} {x}'
short=lambda L:[x.replace('Sharpy.Compiler.Tests.','').replace('Sharpy.Lsp.Tests.','LSP:')[:110] for x in L]
OK=lambda x:MIRROR not in x and 'RecordsWhereEveryNameStands' not in x
c,p=test('Sharpy.Compiler.Tests',NEAR); print('CONTROL near passed',p,'failed',short(c),flush=True); near0=set(c); left=[]
for i in ids:
    f,p=test('Sharpy.Compiler.Tests',NEAR,i); f=[x for x in f if x not in near0]
    r={'id':i,'mirror':any(MIRROR in x for x in f),'fact':any(not OK(x) and MIRROR not in x for x in f),'near':short([x for x in f if OK(x)])[:10],'passed':p,'t':round(time.time()-t0)}
    if not r['near']: left.append(i)
    print('FACT',json.dumps(r),flush=True)
print('LEFT',len(left),' '.join(left),flush=True); A='|'.join(left)
for proj,flt in(('Sharpy.Compiler.Tests',SUITE),('Sharpy.Lsp.Tests','Category!=Benchmark')):
    F,p=test(proj,flt,A); F=[x for x in F if OK(x)]; print('GROUP',proj,'passed',p,'failed',len(F),short(F)[:60],'t',round(time.time()-t0),flush=True)
    M=sorted({x.split('(')[0] for x in F})[:150]
    if M:
        q='|'.join('FullyQualifiedName~'+x for x in M); z,p=test(proj,q); z=set(z); print('GROUP control',p,short(sorted(z))[:30],flush=True); seen=set()
        for i in left:
            f,p=test(proj,q,i); f=[x for x in f if x not in z and OK(x)]; seen|=set(f); print('SINGLE',proj,json.dumps({'id':i,'n':len(f),'failed':short(f)[:8],'passed':p}),flush=True)
        print('ONLY-TOGETHER',short([x for x in F if x not in seen and x not in z])[:30],flush=True)
print('REC base',rec('r0'),flush=True); print('REC all',rec('r1',A,'r0'),'t',round(time.time()-t0),flush=True)
c=open(f'{T}/r1/compare.txt').read(); print(c[:3000],flush=True)
D=sorted(set(re.findall(r'^differs (.+?)(?: \[.*)?$',c,re.M))); print('DIFFERS',len(D),D[:40],flush=True)
if D:
    import random; random.seed(1); D=random.sample(D,min(len(D),400)); q='^('+'|'.join(re.escape(x) for x in D)+')$'
    print('REC f0',rec('f0',None,None,q),flush=True)
    for i in left: print('RECSINGLE',i,rec('f1',i,'f0',q),flush=True)
print('DONE',round(time.time()-t0))
