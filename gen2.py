"""kind -> (program of depth n, limit). Slice 2's kinds plus those of this slice."""
import sys,os; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
import gen1
K={k:(f,min(l,55) if k in {'nl_ap','nl_ap1','nl_apo','ns_spread','l_ovl','l_kwonly','l_meth','l_methgen','l_methgenov','l_two','nc_generic_list','nc_clr_ctor'} else l) for k,(f,l) in gen1.K.items() if k!='al_union'}; I=lambda i:'    '*i
BIG=100000
PRE='''class C:
    me: C
    v: int
    def __init__(self):
        self.me = self
        self.v = 1
    def m(self) -> C:
        return self
    def __enter__(self) -> C:
        return self
    def __exit__(self) -> None:
        pass
class D(C):
    def __init__(self):
        super().__init__()
union Tr:
    case Leaf(v: int)
    case Nd(t: Tr)
@dataclass
class P:
    a: object
def f(x: int) -> int:
    return x
def h(a: int, b: int) -> int:
    return a
'''
def add(n,limit): 
    def d(fn): K[n]=(fn,limit); return fn
    return d
def ex(name,e,limit=110,pre='    x: int = 1\n    xs: list[int] = [1]\n    b: bool = True\n    c = C()\n    o: int? = Some(1)\n    ob: object = 1\n    co: C? = Some(c)\n    s: str = "a"\n',tail='    print({})\n'):
    K[name]=(lambda n:PRE+'def main():\n'+pre+tail.format(e(n)),limit)
R=lambda o,s,c,n:o*n+s+c*n
# operators
ex('x_bin_right',lambda n:R('(x + ','x',')',n)); ex('x_bin_chain',lambda n:'x'+' + x'*n,BIG); ex('x_bin_mul',lambda n:R('(x * ','x',')',n)); ex('x_bin_pow',lambda n:'x'+' ** x'*n,110)
ex('x_and',lambda n:R('(b and ','b',')',n)); ex('x_or',lambda n:R('(b or ','b',')',n)); ex('x_and_chain',lambda n:'b'+' and b'*n,BIG); ex('x_or_chain',lambda n:'b'+' or b'*n,BIG)
ex('x_andor_mix',lambda n:R('(b and (b or ','b','))',n),55); ex('x_not',lambda n:'not '*n+'b'); ex('x_not_paren',lambda n:R('not (','b',')',n)); ex('x_unary',lambda n:R('-(','x',')',n)); ex('x_invert',lambda n:R('~(','x',')',n))
ex('x_cmp',lambda n:R('((x < ','x',') == b)' if 0 else ')',n) if 0 else R('(b == ','b',')',n)); ex('x_cmp_chain',lambda n:'x'+' <= x'*n,BIG); ex('x_in',lambda n:R('((','b',') in [True])',n),55)
ex('x_cond',lambda n:R('(x if b else ','x',')',n)); ex('x_condtest',lambda n:'(x if '+R('(b if ','b',' else b)',n)+' else x)'); ex('x_condthen',lambda n:R('(','x',' if b else x)',n))
ex('x_coalesce',lambda n:'o'+' ?? o'*n+' ?? x',BIG); ex('x_coalesce_n',lambda n:R('(o ?? ','x',')',n)); ex('x_cast',lambda n:R('(','x',' as! int)',n)); ex('x_castopt',lambda n:R('((','x',' as? int) ?? 1)',n),55); ex('x_try',lambda n:R('(try ','f(x)',')',n)); ex('x_try_unwrap',lambda n:R('(try ','f(x)',').unwrap()',n))
ex('x_strcat',lambda n:R('(s + ','s',')',n)); ex('x_and_none',lambda n:R('(co is not None and ','b',')',n)); ex('x_and_none_chain',lambda n:'co is not None'+' and co is not None'*n,BIG); ex('x_or_none_chain',lambda n:'co is None'+' or co is None'*n,BIG)
ex('x_and_isinst_chain',lambda n:'isinstance(ob, int)'+' and isinstance(ob, int)'*n,BIG); ex('x_not_none',lambda n:R('not (','co is None',')',n))
ex('x_walrus',lambda n:''.join(f'(w{i} := ' for i in range(n))+'x'+')'*n); ex('x_walrus_and',lambda n:''.join(f'((w{i} := ' for i in range(n))+'b'+') and b)'*n,55)
# collections
ex('x_list',lambda n:R('[','x',']',n)); ex('x_set',lambda n:R('len({','x','})',n),55); ex('x_tuple',lambda n:R('(','x',',)',n)); ex('x_dict',lambda n:R('{1: ','x','}',n)); ex('x_tuple2',lambda n:R('(1, ','x',')',n))
ex('x_listcomp',lambda n:R('[y for y in ','xs',']',n)); ex('x_listcomp_el',lambda n:''.join('[' for i in range(n))+'x'+''.join(f' for y{i} in xs]' for i in range(n))); ex('x_setcomp',lambda n:R('{y for y in ','xs','}',n)); ex('x_dictcomp',lambda n:R('{y: 1 for y in ','xs','}',n)); ex('x_comp_if',lambda n:R('len([y for y in xs if ','b','])  > 0' if 0 else ' == b])',n) if 0 else ''.join(f'[y{i} for y{i} in xs if len(' for i in range(n))+'xs'+') > 0]'*n,50); ex('x_genexp',lambda n:R('sum(y for y in [','x','])',n),50)
ex('x_slice',lambda n:R('xs[','0',':][0]',n) if 0 else 'xs'+'[0:]'*n,BIG); ex('x_slice_in',lambda n:R('len(xs[','0',':])',n),50); ex('x_index',lambda n:R('xs[','0',']',n)); ex('x_star_list',lambda n:R('[*','xs',']',n)); ex('x_spread_dict',lambda n:R('{**','{1: 1}','}',n))
ex('x_lambda',lambda n:R('(lambda: ','x',')',n),55); ex('x_lambda_call',lambda n:R('(lambda: ','x',')()',n),50); ex('x_pipe',lambda n:'x'+' |> f'*n,BIG); ex('x_pipecall',lambda n:'x'+' |> h(1)'*n,BIG); ex('x_pipe_nest',lambda n:R('(x |> h(','x','))',n),50); ex('x_pipe_lam',lambda n:'x'+' |> (lambda q: q)'*n if 0 else 'x'+' |> f |> str |> len'*n,BIG)
ex('x_member',lambda n:'c'+'.me'*n,BIG); ex('x_mcall',lambda n:'c'+'.m()'*n,BIG); ex('x_call',lambda n:R('f(','x',')',n)); ex('x_union',lambda n:R('Tr.Nd(','Tr.Leaf(1)',')',n)); ex('x_fstring',lambda n:'f"'+'{f(1)}'*n+'"',BIG)
# expected types flow in
@add('x_list_typed',110)
def _(n): return PRE+f'def main():\n    a: {"list["*n}int{"]"*n} = {"["*n}1{"]"*n}\n    print(1)\n'
@add('x_tuple_typed',110)
def _(n): return PRE+f'def main():\n    a: {"tuple[int, "*n}int{"]"*n} = {"(1, "*n}1{")"*n}\n    print(1)\n'
@add('x_dict_typed',110)
def _(n): return PRE+f'def main():\n    a: {"dict[int, "*n}int{"]"*n} = {"{1: "*n}1{"}"*n}\n    print(1)\n'
@add('x_cond_slot',110)
def _(n): return PRE+f'def main():\n    b = True\n    a: int? = {"(None() if b else "*n}Some(1){")"*n}\n    print(1)\n'
# targets
@add('t_unpack',110)
def _(n): return 'def main():\n    '+'('*n+'a'+',)'*n+' = '+'('*n+'1'+',)'*n+'\n    print(a)\n'
@add('t_unpack2',110)
def _(n): return 'def main():\n    '+''.join(f'(a{i}, ' for i in range(n))+'a'+')'*n+' = '+'(1, '*n+'1'+')'*n+'\n    print(a)\n'
@add('t_for',110)
def _(n): return 'def main():\n    for '+''.join(f'(a{i}, ' for i in range(n))+'a'+')'*n+' in ['+'(1, '*n+'1'+')'*n+']:\n        print(a)\n'
@add('t_comp',110)
def _(n): return 'def main():\n    print([a for '+''.join(f'(a{i}, ' for i in range(n))+'a'+')'*n+' in ['+'(1, '*n+'1'+')'*n+']])\n'
@add('t_member_store',BIG)
def _(n): return PRE+f'def main():\n    c = C()\n    c{".me"*n}.v = 1\n'
@add('t_aug_store',BIG)
def _(n): return PRE+f'def main():\n    c = C()\n    c{".me"*n}.v += 1\n'
@add('t_index_store',BIG)
def _(n): return f'def j(a: {"list["*n}int{"]"*n}):\n    a{"[0]"*n} = 1\ndef main():\n    print(1)\n'
# blocks
def blk(name,open_,pre='',head='',limit=BIG,seed='x = 1',tail=None):
    def g(n):
        o=[PRE+'def main():' if not head else PRE+head]; 
        for l in ('x: int = 0','xs: list[int] = [1]','b: bool = True','co: C? = Some(C())','ob: object = 1','tt: Tr = Tr.Leaf(1)')+((pre,) if pre else ()): o.append(I(1)+l)
        for i in range(n): o.append(I(i+1)+open_(i))
        o.append(I(n+1)+seed)
        if tail:
            for i in range(n-1,-1,-1): o+=[I(i+1)+tail[0],I(i+2)+tail[1]]
        return '\n'.join(o)+'\n'
    K[name]=(g,limit)
blk('b_if',lambda i:'if x < 5:'); blk('b_else',lambda i:'if x < 5:\n'+I(i+2)+'x = 2\n'+I(i+1)+'else:'); blk('b_while',lambda i:'while x < 5:'); blk('b_for',lambda i:f'for i{i} in xs:'); blk('b_for_range',lambda i:f'for i{i} in range(3):'); blk('b_with',lambda i:f'with C() as c{i}:'); blk('b_try',lambda i:'try:',tail=('except ValueError:','x = 2')); blk('b_tryfin',lambda i:'try:',tail=('finally:','x = 2'))
blk('b_except',lambda i:'try:\n'+I(i+2)+'x = 2\n'+I(i+1)+f'except ValueError as e{i}:'); blk('b_finally',lambda i:'try:\n'+I(i+2)+'x = 2\n'+I(i+1)+'finally:'); blk('b_tryelse',lambda i:'try:\n'+I(i+2)+'x = 2\n'+I(i+1)+f'except ValueError:\n'+I(i+2)+'x = 3\n'+I(i+1)+'else:')
blk('b_if_none',lambda i:'if co is not None:'); blk('b_if_isinst',lambda i:'if isinstance(ob, int):'); blk('b_if_and',lambda i:'if co is not None and x < 3:'); blk('b_whileelse',lambda i:'while x < 5:\n'+I(i+2)+'x = 2\n'+I(i+1)+'else:'); blk('b_forelse',lambda i:f'for i{i} in xs:\n'+I(i+2)+'x = 2\n'+I(i+1)+'else:')
@add('b_match',BIG)
def _(n): return '\n'.join(['def main():',I(1)+'x: int = 0']+[l for i in range(n) for l in (I(2*i+1)+'match x:',I(2*i+2)+'case 0:')]+[I(2*n+1)+'x = 1'])+'\n'
@add('b_match_union',BIG)
def _(n): return PRE+'\n'.join(['def main():',I(1)+'t: Tr = Tr.Leaf(1)',I(1)+'x: int = 0']+[l for i in range(n) for l in (I(2*i+1)+'match t:',I(2*i+2)+f'case Leaf(v{i}):')]+[I(2*n+1)+'x = 1'])+'\n'
@add('b_elif',BIG)
def _(n): return 'def main():\n    x: int = 0\n    if x == 0:\n        x = 1\n'+''.join(f'    elif x == {i}:\n        x = 1\n' for i in range(1,n+1))
@add('b_mixed',BIG)
def _(n):
    o=[PRE+'def main():',I(1)+'x: int = 0',I(1)+'xs: list[int] = [1]']; d=1; t=[]
    ops=['if x < 5:','while x < 5:','for i{0} in xs:','with C() as c{0}:']
    for i in range(n): o.append(I(d)+ops[i%4].format(i)); d+=1
    return '\n'.join(o+[I(d)+'x = 1'])+'\n'
# declarations
@add('d_def',BIG)
def _(n): return '\n'.join([I(i)+f'def f{i}() -> int:' for i in range(n)]+[I(n)+'return 1']+[I(i)+f'return f{i}()' for i in range(n-1,0,-1)]+['def main():','    print(f0())'])+'\n'
@add('d_def_param',BIG)
def _(n): return '\n'.join([I(i)+f'def f{i}(a{i}: int = 1) -> int:' for i in range(n)]+[I(n)+'return a0']+[I(i)+f'return f{i}(1)' for i in range(n-1,0,-1)]+['def main():','    print(f0(1))'])+'\n'
@add('d_def_generic',BIG)
def _(n): return '\n'.join([I(i)+f'def f{i}[T{i}](a{i}: T{i}) -> T{i}:' for i in range(n)]+[I(n)+f'return a{n-1}']+[I(i)+f'return a{i-1}' for i in range(n-1,0,-1)]+['def main():','    print(f0(1))'])+'\n'
@add('d_def_void',BIG)
def _(n): return '\n'.join([I(i)+f'def f{i}():' for i in range(n)]+[I(n)+'pass','def main():','    f0()'])+'\n'
@add('d_def_if',BIG)
def _(n): return '\n'.join([l for i in range(n) for l in(I(2*i)+f'def f{i}():',I(2*i+1)+'if True:')]+[I(2*n)+'pass','def main():','    f0()'])+'\n'
@add('d_class',BIG)
def _(n): return '\n'.join([I(i)+f'class N{i}:' for i in range(n)]+[I(n)+'v: int = 1','def main():','    print(1)'])+'\n'
@add('d_class_init',BIG)
def _(n): return '\n'.join([l for i in range(n) for l in (I(i)+f'class N{i}:',I(i+1)+'v: int',I(i+1)+'def __init__(self):',I(i+2)+'self.v = 1')]+['def main():','    print(1)'])+'\n'
@add('d_struct',BIG)
def _(n): return '\n'.join([l for i in range(n) for l in (I(i)+f'struct N{i}:',I(i+1)+'v: int',I(i+1)+'def __init__(self):',I(i+2)+'self.v = 1')]+['def main():','    print(1)'])+'\n'
@add('d_prop_if',BIG)
def _(n): return 'class Q:\n    v: int\n    def __init__(self):\n        self.v = 1\n    property get p(self) -> int:\n'+'\n'.join([I(i+2)+'if self.v > 0:' for i in range(n)]+[I(n+2)+'return 1'])+'\n        return 2\ndef main():\n    print(Q().p)\n'
@add('d_lambda_def',50)
def _(n): return '\n'.join([I(i)+f'def f{i}() -> int:' for i in range(n)]+[I(n)+'return (lambda: 1)()']+[I(i)+f'return (lambda: f{i}())()' for i in range(n-1,0,-1)]+['def main():','    print(f0())'])+'\n'
# supertypes and types
@add('s_chain',BIG)
def _(n): return 'class C0:\n    pass\n'+''.join(f'class C{i}(C{i-1}):\n    pass\n' for i in range(1,n+1))+f'def h(c: C0):\n    pass\ndef main():\n    a: C0 = C{n}()\n    h(C{n}())\n    print(isinstance(a, C{n}))\n'
@add('s_chain_generic',BIG)
def _(n): return 'class C0[T]:\n    pass\n'+''.join(f'class C{i}[T](C{i-1}[T]):\n    pass\n' for i in range(1,n+1))+f'def h(c: C0[int]):\n    pass\ndef main():\n    a: C0[int] = C{n}[int]()\n    h(C{n}[int]())\n'
@add('s_iface',BIG)
def _(n): return 'interface I0:\n    def m(self) -> int: ...\n'+''.join(f'interface I{i}(I{i-1}):\n    def m{i}(self) -> int: ...\n' for i in range(1,n+1))+f'def h(c: I0):\n    pass\ndef j(c: I{n}):\n    a: I0 = c\n    h(c)\ndef main():\n    print(1)\n'
@add('s_override',BIG)
def _(n): return 'class C0:\n    @virtual\n    def m(self) -> int:\n        return 1\n'+f''.join(f'class C{i}(C{i-1}):\n    @override\n    def m(self) -> int:\n        return super().m()\n' for i in range(1,n+1))+f'def main():\n    a: C0 = C{n}()\n    print(a.m())\n'
@add('s_super_field',BIG)
def _(n): return 'class C0:\n    @virtual\n    def m(self) -> int:\n        return 1\n'+''.join(f'class C{i}(C{i-1}):\n    pass\n' for i in range(1,n+1))+f'class Z(C{n}):\n    @override\n    def m(self) -> int:\n        return super().m()\ndef main():\n    print(Z().m())\n'
def assign(name,ty,limit=BIG): K[name]=(lambda n:f'def j(a: {ty(n)}):\n    b: {ty(n)} = a\n    b = a\ndef main():\n    print(1)\n',limit)
assign('y_list',lambda n:'list['*n+'int'+']'*n); assign('y_dict',lambda n:'dict[int, '*n+'int'+']'*n); assign('y_tuple',lambda n:'tuple[int, '*n+'int'+']'*n); assign('y_fn',lambda n:'() -> '*n+'int'); assign('y_fnarg',lambda n:'('*n+'int'+') -> int'*n); assign('y_opt',lambda n:'list['*n+'int'+']?'*n); assign('y_res',lambda n:'list['*n+'int'+'!str]'*n if 0 else 'tuple['*n+'int'+', str]'*n)
@add('y_covar',BIG)
def _(n): return f'class A:\n    pass\nclass B(A):\n    pass\ndef j(a: {"tuple[int, "*n}B{"]"*n}):\n    b: {"tuple[int, "*n}A{"]"*n} = a\ndef main():\n    print(1)\n'
@add('y_fncovar',BIG)
def _(n): return f'class A:\n    pass\nclass B(A):\n    pass\ndef j(a: {"() -> "*n}B):\n    b: {"() -> "*n}A = a\ndef main():\n    print(1)\n'
@add('y_mismatch',BIG)
def _(n): return f'def j(a: {"list["*n}int{"]"*n}):\n    b: {"list["*n}str{"]"*n} = a\ndef main():\n    print(1)\n'
@add('y_isinst',BIG)
def _(n): return f'def j(a: object):\n    if isinstance(a, {"list["*n}int{"]"*n}):\n        print(1)\ndef main():\n    print(1)\n'
@add('y_cast',BIG)
def _(n): return f'def j(a: object):\n    b = a as! {"list["*n}int{"]"*n}\ndef main():\n    print(1)\n'
@add('y_comp',BIG)
def _(n): return f'def j(a: {"list["*n}int{"]"*n}):\n    b = [q for q in a]\n    c = {{q: 1 for q in [1]}}\n    for z in a:\n        print(1)\ndef main():\n    print(1)\n'
# patterns
def pat(name,ty,val,p,limit=110,extra=''): K[name]=(lambda n:PRE+extra+f'def j(t: {ty(n)}) -> int:\n    match t:\n        case {p(n)}:\n            return 1\n        case _:\n            return 2\ndef main():\n    print(1)\n',limit)
pat('p_union',lambda n:'Tr',0,lambda n:'Nd('*n+'Leaf(v)'+')'*n); pat('p_union_dot',lambda n:'Tr',0,lambda n:'Tr.Nd('*n+'Tr.Leaf(v)'+')'*n); pat('p_tuple',lambda n:'tuple[int, '*n+'int'+']'*n,0,lambda n:''.join(f'(v{i}, ' for i in range(n))+'z'+')'*n); pat('p_list',lambda n:'list['*n+'int'+']'*n,0,lambda n:'['*n+'z'+']'*n)
pat('p_or',lambda n:'int',0,lambda n:'0'+''.join(f' | {i}' for i in range(1,n+1)),BIG); pat('p_and',lambda n:'int',0,lambda n:'> 0'+' and < 100'*n,BIG); pat('p_or_nest',lambda n:'int',0,lambda n:'(1 | '*n+'2'+')'*n); pat('p_and_nest',lambda n:'int',0,lambda n:'(> 1 and '*n+'< 9'+')'*n);  pat('p_as',lambda n:'int',0,lambda n:'('*n+'1'+''.join(f' as v{i})' for i in range(n)))
pat('p_class',lambda n:'object',0,lambda n:'P(a='*n+'1'+')'*n); pat('p_some',lambda n:'list['*0+'int'+'?'*1,0,lambda n:'Some('*1+'z'+')'*1); pat('p_guard_and',lambda n:'int',0,lambda n:'z if '+'(z > 0 and '*n+'z > 1'+')'*n)
@add('p_matchexpr',110)
def _(n):
    o=['def j(x: int) -> int:',I(1)+'return match x:']
    for i in range(n): o.append(I(i+2)+f'case {i}: match x:')
    o.append(I(n+2)+'case _: 1')
    for i in range(n-1,-1,-1): o.append(I(i+2)+'case _: 1')
    return '\n'.join(o)+'\ndef main():\n    print(1)\n'
@add('p_match_subject',50)
def _(n):
    return 'def j(x: int) -> int:\n    match '+'(lambda: '*0+'f('*0+'x'+':\n        case 0:\n            return 1\n        case _:\n            return 2\ndef main():\n    print(1)\n'
@add('b_defer',BIG)
def _(n): return '\n'.join(['def main():',I(1)+'x: int = 0']+[I(i+1)+'defer:' for i in range(n)]+[I(n+1)+'x = 1'])+'\n'
@add('b_defer_try',BIG)
def _(n): return '\n'.join(['def main():',I(1)+'x: int = 0',I(1)+'defer:']+[I(i+2)+'if x < 3:' for i in range(n)]+[I(n+2)+'x = 1'])+'\n'
@add('n_while_and',110)
def _(n): return PRE+'def j(co: C?):\n    while '+R('(co is not None and ','co.v > 0',')',n)+':\n        print(co.v)\ndef main():\n    print(1)\n'
@add('n_if_not_or',110)
def _(n): return PRE+'def j(co: C?):\n    if '+R('(co is None or ','co.v > 0',')',n)+':\n        return\n    print(co.v)\ndef main():\n    print(1)\n'
@add('n_if_chain',BIG)
def _(n): return PRE+'def j(co: C?):\n    if co is not None'+' and co.v > 0'*n+':\n        print(co.v)\ndef main():\n    print(1)\n'
@add('n_assert',110)
def _(n): return PRE+'def j(co: C?):\n    assert '+R('not (','co is None',')',n)+'\ndef main():\n    print(1)\n'
@add('n_n6',BIG)
def _(n): return '\n'.join(['def main():','    a = 1']+[l for i in range(1,n+1) for l in(I(i)+f'def f{i}():',I(i+1)+'nonlocal a',I(i+1)+'a = a + 1')])+'\n'
@add('n_refused_chain',BIG)
def _(n): return 'def main():\n    print(a0)\n    global a0\n    x = 1\n    def g():\n        print(x)\n        nonlocal x\n        x = x'+' + x'*n+'\n    g()\na0: int = 1\n'
@add('n_refused_blocks',BIG)
def _(n): return 'def main():\n    x = 1\n    def g():\n        print(x)\n        nonlocal x\n'+'\n'.join([I(i+2)+'if x < 5:' for i in range(n)]+[I(n+2)+'x = 1'])+'\n    g()\n'
@add('n_n6_target',110)
def _(n): return 'def main():\n    a = 1\n    def g():\n        nonlocal a\n        '+'('*n+'a'+',)'*n+' = '+'('*n+'1'+',)'*n+'\n    g()\n    print(a)\n'
@add('n_n6_target_index',110)
def _(n): return 'def main():\n    a = 0\n    xs: list[int] = [0]\n    def g():\n        nonlocal a\n        '+'xs['*n+'a'+']'*n+' = 1\n    g()\n    print(a)\n'
@add('b_fin_if',BIG)
def _(n): return 'def main():\n    x = 1\n    try:\n        x = 2\n    finally:\n'+'\n'.join([I(i+2)+'if x < 5:' for i in range(n)]+[I(n+2)+'x = 1'])+'\n'
@add('b_fin_loops',BIG)
def _(n): return 'def main():\n    x = 1\n    try:\n        x = 2\n    finally:\n'+'\n'.join([I(i+2)+'while x < 5:' for i in range(n)]+[I(n+2)+'break'])+'\n'
@add('b_range_body',BIG)
def _(n): return 'def main():\n    x = 1\n    for i in range(5):\n'+'\n'.join([I(i+2)+'if x < 5:' for i in range(n)]+[I(n+2)+'x = i'])+'\n'
@add('b_range_expr',BIG)
def _(n): return 'def main():\n    x = 1\n    for i in range(5):\n        x = i'+' + x'*n+'\n'
@add('b_with_dunder',BIG)
def _(n): return PRE+'\n'.join(['def main():',I(1)+'x: int = 0']+[I(i+1)+f'with C() as c{i}, C() as d{i}:' for i in range(n)]+[I(n+1)+'x = 1'])+'\n'
@add('b_with_clr',BIG)
def _(n): return '\n'.join(['from system.io import MemoryStream','def main():',I(1)+'x: int = 0']+[I(i+1)+f'with MemoryStream() as c{i}:' for i in range(n)]+[I(n+1)+'x = 1'])+'\n'
@add('d_observer',BIG)
def _(n): return PRE+'class Q:\n    property get p(self) -> int:\n'+'\n'.join([I(i+2)+'while True:' for i in range(n)]+[I(n+2)+'return 1'])+'\ndef main():\n    print(Q().p)\n'
@add('d_iface_nest',BIG)
def _(n): return '\n'.join([I(i)+f'class N{i}:' for i in range(n)]+[I(n)+'def m(self) -> int:',I(n+1)+'return 1','def main():','    print(1)'])+'\n'
@add('x_modarg',55)
def _(n): return PRE+'from system import Int32\ndef main():\n    s: str = "1"\n    print('+'f(1 if Int32.try_parse(s, out v0) else '*n+'1'+')'*n+')\n'
def prog(k,n): return K[k][0](n)
if __name__=='__main__':
    # gen2.py <outdir> <n unbounded> [frac] : one file per kind; n = min(limit, n)
    d,n0=sys.argv[1],int(sys.argv[2]); frac=float(sys.argv[3]) if len(sys.argv)>3 else 1; os.makedirs(d,exist_ok=True)
    for kd,(fn,l) in K.items():
        n=max(2,int((min(l,n0))*frac)); p=f'{d}/{kd}.{n}.spy'; open(p,'w').write(prog(kd,n)); print(p)
        if kd.startswith('b_defer'): open(p[:-4]+'.features','w').write('defer\n')
