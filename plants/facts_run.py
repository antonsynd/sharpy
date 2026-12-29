import subprocess,sys,os,re,json,time
src,ids,deep=sys.argv[1],sys.argv[2].split(),sys.argv[3]!='near'; T=os.environ['RUNNER_TEMP']; t0=time.time()
def test(proj,f,plant=None,extra=None):
    e=dict(os.environ,**(extra or {})); e.pop('SXD_PLANT',None)
    if plant: e['SXD_PLANT']=plant
    try: p=subprocess.run(['dotnet','test','src/'+proj,'--no-build','--filter',f,'--logger','console;verbosity=normal'],cwd=src,capture_output=True,text=True,env=e,timeout=2400)
    except subprocess.TimeoutExpired: return ['TIMEOUT'],0
    o=p.stdout+p.stderr; m=re.search(r'Passed: (\d+)',o)
    if not m: print('NOSUMMARY',plant,o[-1500:],flush=True)
    return sorted(set(re.findall(r'^\s+Failed (\S+)',o,re.M))),int(m[1]) if m else -1
N='FullyQualifiedName~'
MIRROR='SymbolFactMirrorConformanceTests'
NEAR='|'.join(N+x for x in(MIRROR,'ModuleLoader','NameResolver','ImportResolver','ImportSymbolResolution','ImportedStub','MemberSymbolPosition','SymbolSerializer','BacktickEscape','InterfaceMemberNameMatrix','ModuleMemberImportAccess','N6EscapedIdentity','ParameterSymbolMap','SymbolTableMerge'))
if sys.argv[3]=='calls': NEAR='|'.join(N+x for x in 'Tests.Semantic.NameResolver ImportRedirect MemberEnclosingTypeCollision NestedDeclarationMatrix TypeResolverTests InheritanceResolver ConstEligib CodeGenInfoComputerTests ModuleMemberImportAccess DeclarationKind N6EscapedIdentity N6LookupCensus BinderSiteRoster DispatchSiteInventory DiagnosticCodeEmissionSite'.split())
SUITE='Category!=Benchmark&FullyQualifiedName!~EmittedCodeIdentityTests'
def rec(out,plant=None,base=None):
    x={'SHARPY_EMIT_IDENTITY_OUT':f'{T}/{out}','SHARPY_EMIT_IDENTITY_LEGS':'wrong,probes,c,d,lsp,shapes'}
    if base: x.update(SHARPY_EMIT_IDENTITY_BASE=f'{T}/{base}',SHARPY_EMIT_IDENTITY_PARTIAL='1')
    subprocess.run(['rm','-rf',f'{T}/{out}']); f,p=test('Sharpy.Compiler.Tests','FullyQualifiedName~.EmittedCodeIdentityTests.Record_',plant,x)
    try:
        s=open(f'{T}/{out}/summary.txt').readline().strip(); c=open(f'{T}/{out}/compare.txt').read() if base else ''
        return s+' | '+','.join(re.findall(r'^(?:channel|differs)[^\n]{0,80}',c,re.M)[:8])
    except OSError as x: return f'no record {f} {x}'
short=lambda L:[x.replace('Sharpy.Compiler.Tests.','').replace('Sharpy.Lsp.Tests.','LSP:')[:110] for x in L]
c,p=test('Sharpy.Compiler.Tests',NEAR); print('CONTROL near passed',p,'failed',short(c),flush=True); near0=set(c); suite0=lsp0=None
print('time',round(time.time()-t0),flush=True)
for i in ids:
    f,p=test('Sharpy.Compiler.Tests',NEAR,i); f=[x for x in f if x not in near0]
    r={'id':i,'mirror':[x.split('.')[-1] for x in f if MIRROR in x],'fact':any('RecordsWhereEveryNameStands' in x for x in f),'near':short([x for x in f if MIRROR not in x and 'RecordsWhereEveryNameStands' not in x])[:12],'nearpassed':p}
    if deep and not r['near']:
        if suite0 is None:
            suite0=set(test('Sharpy.Compiler.Tests',SUITE)[0]); lsp0=set(test('Sharpy.Lsp.Tests','Category!=Benchmark')[0]); print('CONTROL suite',short(sorted(suite0)),'lsp',short(sorted(lsp0)),flush=True); print('REC0',rec('r0'),'AA',rec('r1',None,'r0'),flush=True)
        a,p=test('Sharpy.Compiler.Tests',SUITE,i); b,q=test('Sharpy.Lsp.Tests','Category!=Benchmark',i)
        ok=lambda x:MIRROR not in x and 'RecordsWhereEveryNameStands' not in x
        r.update(suite=short([x for x in a if x not in suite0 and ok(x)])[:12],suitepassed=p,lsp=short([x for x in b if x not in lsp0])[:12],lsppassed=q,rec=rec('r1',i,'r0'))
    r['t']=round(time.time()-t0); print('FACT',json.dumps(r),flush=True)
print('DONE',len(ids))
