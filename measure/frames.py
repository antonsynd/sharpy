"""frames.py read <jit listing> <graph> -> <json>; frames.py diff <a.json> <b.json> [--all]
Frame of a method = return address + pushes + the sub of its first prolog; a funclet (catch, finally, filter) has its own, the largest is kept as well."""
import re,sys,json,collections
HEAD=re.compile(r'^; Assembly listing for method (.*) \((\S+?)\)\s*$')
def parse(path):
    out=collections.defaultdict(list); cur=None
    def flush():
        if cur: out[cur['n']].append(((cur['main'] or 0)+cur.get('loc',0),cur['fun']))
    prev=''; st=None; fresh=False
    with open(path,errors='replace') as f:
        for l in f:
            if l.startswith('; Assembly listing'):
                flush(); m=HEAD.match(l); cur={'n':m.group(1) if m else l[29:].strip(),'main':None,'fun':0}; st=None; continue
            if cur is None: continue
            if l.startswith('G_M'):
                # a prolog can run over several groups; a group that begins with push starts one
                if st is not None and st['open'] and not st['any']: pass
                fresh=True; continue
            s=l.strip()
            if not s or s[0]==';': continue
            op,_,arg=s.partition(' '); arg=arg.strip()
            if op=='push' and (st is None or fresh and not st['open']):
                st={'open':True,'b':8,'any':True}; cur['cur']=st
            if cur['main'] is None and st is None:   # no push at all
                st={'open':True,'b':8,'any':True}
            if st and st['open']:
                fresh=False
                if op=='push' : st['b']+=8
                elif op=='sub' and arg.startswith('rsp,'):
                    st['b']+=int(arg.split(',')[1].strip(),0); done(cur,st)
                elif op=='lea' and arg.startswith('r11, [rsp-'): st['b']+=int(arg[10:-1],0); done(cur,st)
                elif op in('vzeroupper','lea','mov') and 'rsp' not in arg and op!='vzeroupper' or op in('call','jmp','ret','test','cmp','pop'): done(cur,st)
            elif op=='sub' and arg.startswith('rsp,') and not (st and st['open']) and arg[4:].strip().isdigit():
                n=int(arg[4:])
                if prev.startswith('test     dword ptr [rsp'): cur['loc']=cur.get('loc',0)+n   # a stackalloc of constant size that the JIT leaves in the body
                elif fresh: cur['fun']=max(cur['fun'],8+n)                                       # a funclet without pushes
            prev=s
            fresh=False
    flush(); return out
def done(cur,st):
    st['open']=False
    if cur['main'] is None: cur['main']=st['b']
    else: cur['fun']=max(cur['fun'],st['b'])
SQ=[(re.compile(r'<>c__DisplayClass\d+_\d+'),'<>c__DisplayClass'),(re.compile(r'\|\d+_\d+'),'|'),(re.compile(r'>b__\d+(_\d+)?'),'>b__'),(re.compile(r'>d__\d+'),'>d__'),(re.compile(r'<>f__AnonymousType\d+'),'<>f__AnonymousType')]
def norm(n):
    for r,t in SQ: n=r.sub(t,n)
    return n
def short(n):
    n=re.sub(r'\bSharpy\.Compiler\.(\w+\.)*?(?=[A-Z<]\w*[:,)\[\]`+]|<)','',n); return re.sub(r'System\.(\w+\.)*','',n)
def read(jit,graph):
    cyc={l.split('\t')[0] for l in open(graph) if '\t' in l}
    r=collections.defaultdict(list)
    for n,v in parse(jit).items():
        t=re.sub(r'\[.*?\](?=:)','',n.split('(')[0]); k=re.sub(r'\[[^\]]*\]$','',t)
        for x in v: r[norm(n)].append([x[0],x[1],k in cyc])
    return {n:sorted(v) for n,v in r.items()}
def diff(a,b,all=False):
    """rows (kind, recursive, name, old, new); a method whose signature changed is held against its old self where the name is unique"""
    a={n:v for n,v in a.items() if 'Sharpy.' in n.split('[')[0].split('(')[0]}; b={n:v for n,v in b.items() if 'Sharpy.' in n.split('[')[0].split('(')[0]}
    head=lambda n:n.split('(')[0]; gone=collections.defaultdict(list); new=collections.defaultdict(list)
    for n in a:
        if n not in b: gone[head(n)].append(n)
    for n in b:
        if n not in a: new[head(n)].append(n)
    pair={new[h][0]:gone[h][0] for h in new if len(new[h])==1==len(gone.get(h,()))}; a={n:v for n,v in a.items()}
    for n,o in pair.items(): a[n]=a.pop(o)
    R=[]
    for n in sorted(set(a)|set(b)):
        x,y=a.get(n,[]),b.get(n,[]); sx,sy=[v[:2] for v in x],[v[:2] for v in y]
        if sx==sy: continue
        rec=any(v[2] for v in x+y)
        kind='new' if not x else 'gone' if not y else 'count' if len(x)!=len(y) else 'larger' if any(q[0]>p[0] or sum(q)>sum(p) for p,q in zip(sx,sy)) else 'smaller'
        R.append((kind,rec,n,sx,sy))
    return R
if __name__=='__main__':
    if sys.argv[1]=='read':
        d=read(sys.argv[2],sys.argv[3]); json.dump(d,open(sys.argv[4],'w')); print(len(d),'names',sum(map(len,d.values())),'methods',sum(v[2] for x in d.values() for v in x),'recursive',sum(1 for x in d.values() for v in x if v[0]==0),'without a frame')
    else:
        R=diff(json.load(open(sys.argv[2])),json.load(open(sys.argv[3])))
        print(collections.Counter((k,'recursive' if r else 'other') for k,r,*_ in R))
        for k,r,n,x,y in R:
            if r or '--all' in sys.argv: print(k,'*' if r else ' ',short(n)[:150],x,'->',y)
