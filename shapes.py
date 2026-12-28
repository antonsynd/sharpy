import sys; sys.path.insert(0,'.'); import gen
P=gen.PRE2.replace('class C:\n','class C:\n',1)+'''
class SI:
    a: int
    def __init__(self):
        self.a = 1
    def __init__(self, x: int):
        self.a = x
    def __init__(self, x: str, *, k: int):
        self.a = k
class CA:
    def __call__(self, x: int) -> int:
        return x
union Tr[T]:
    case Leaf(v: T)
    case Two(a: T, b: int)
    case Zed()
type AL = SI
'''
I='import functools\nimport builtins\nfrom system import Math, DateTime, Convert\nfrom system.text import StringBuilder\nfrom system.io import Path\nfrom system.collections.generic import List\n'
L='    a = A()\n    o = SO(Some(1))\n    xs: list[int] = [1]\n    d: dict[str, int] = {"a": 1}\n    sb = StringBuilder()\n    ao: A? = Some(A())\n    ca = CA()\n    fn: (int) -> int = lambda v: v\n    dt = DateTime(2020, 1, 1)\n    cl = List[int]()\n    ob: object = 1\n    ex = ValueError("a")\n'
SH={
'name_only':'a','member_field':'a.v','member_prop':'a.p','member_type_static':'Math.PI','member_str_absent':'"x".nope','member_absent':'a.nope','member_clr':'dt.year','member_exc':'ex.args','member_exc_absent':'ex.nope','member_module':'functools.partial(f, 1)',
'call_plain':'f(1)','call_kw':'f(x=1)','call_defaults':'f2(1, y=2)','call_overload':'ov(1)','call_overload_kw':'ov(x=1)','call_overload2':'ov(1, 2)','call_overload2_kw':'ov(1, y=2)',
'call_generic':'g(1)','call_generic_kw':'g(x=1)','call_generic2':'g2(1, 2)','call_generic_expl':'g[int](1)','call_gen_overload':'og(1)','call_gen_overload_kw':'og(x=1)','call_gen_list':'gl([1])',
'call_variadic':'va(1, 2)','call_spread':'va(*[1, 2])','call_spread_refused':'f(*[1])','call_spread_ov_refused':'ov(*[1])',
'meth_plain':'a.k(1)','meth_kw':'a.k(1, y=2)','meth_generic':'a.g(1)','meth_overload':'a.o(1)','meth_gen_overload':'a.og(1)','meth_overload_kw':'a.o(x=1)','meth_static':'A.s(a)','meth_nullcond':'ao?.m()','meth_list':'xs.append(1)','meth_list_index':'xs.index(1)','meth_dict_get':'d.get("a")','meth_dict_get2':'d.get("a", 1)','meth_str':'"x".strip()','meth_str2':'"x".replace("a", "b")','meth_sort_key':'xs.sort(key=lambda v: v)','dunder':'xs.__len__()',
'ctor_one':'G(1)','ctor_expl':'G[int](1)','ctor_overload':'SI(1)','ctor_overload_kw':'SI("a", k=1)','ctor_alias':'AL(1)','ctor_dc':'DC(1)','ctor_generic_opt':'GO(Some(1), 1)','ctor_none':'A()','ctor_builtin_list':'list([1])','ctor_exc':'ValueError("a")',
'callable_obj':'ca(1)','callable_var':'fn(1)','callable_index':'[f][0](1)','callable_lambda':'(lambda: 1)()',
'clr_static':'Math.abs(-1)','clr_static_max':'Math.max(1, 2)','clr_static_str':'Path.combine("a", "b")','clr_inst':'sb.append("x")','clr_inst_kw':'sb.append(value="x")','clr_ctor':'DateTime(2020, 1, 1)','clr_ctor_generic':'List[int]()','clr_date_add':'dt.add_days(1.0)','clr_ext':'xs.skip(1)','clr_ext_lam':'xs.where(lambda v: v > 1)','clr_ext_first':'xs.first_or_default()','clr_convert':'Convert.to_int32("1")',
'clr_refused_type':'Path.combine(1, "b")','clr_refused_arity':'Math.abs()','clr_refused_none':'Path.combine(None, "b")','clr_refused_kw':'Path.combine(nope="a")','clr_ambig':'Math.abs("a")','clr_ext_refused':'xs.skip("a")',
'some':'opt(Some(1))','some_ov':'oo(Some(1))','some_gen':'go(Some(1), 1)','none_ctor':'opt(None())','ok':'ores(Ok(1))','err':'ores(Err("a"))','union':'Tr.Leaf(1)','union2':'Tr.Two(1, 2)','some_refused':'opt(Some())',
'bi_len':'len(xs)','bi_abs':'abs(-1)','bi_str':'str(1)','bi_int':'int("1")','bi_min':'min(1, 2)','bi_max_key':'max(xs, key=lambda v: v)','bi_sorted':'sorted(xs)','bi_sorted_key':'sorted(xs, key=lambda v: v)','bi_print':'print(1)','bi_range':'range(3)','bi_isinstance':'isinstance(ob, int)','bi_isinstance2':'isinstance(ob, A)','bi_q_len':'builtins.len(xs)','bi_q_str':'builtins.str(1)','bi_q_isinstance':'builtins.isinstance(ob, int)','bi_map_ref':'list(map(str, xs))','bi_map_lam':'list(map(lambda v: v, xs))','bi_filter':'list(filter(lambda v: v > 0, xs))','bi_sum':'sum(xs)','bi_zip':'zip(xs, xs)','bi_enumerate':'enumerate(xs)',
'lam_gen':'ap1(1, lambda v: v)','lam_gen_ov':'apo(1, lambda v: v)','lam_gen0':'ap(lambda: 1)','lam_kwonly':'kw1(1, fn=lambda v: v)','lam_plain':'ovl(lambda v: v)','lam_meth':'o.lm(lambda v: v)','lam_methgen':'o.lg(1, lambda v: v)','lam_ref':'ap1(1, f)','lam_ref_ov':'ap1(1, ov)','ctorref':'ctorcall(int, 1)','ctorref_user':'ap1(1, SI)',
'partial1':'functools.partial(f2, 1)','partial_kw':'functools.partial(f2, y=1)','partial_lam':'functools.partial(lambda p, q: p, 1)','placeholder':'f2(1, _)','placeholder_m':'a.k(_)',
'err_count':'f(1, 2)','err_type':'f("a")','err_kw':'f(z=1)','err_ov':'ov([1])','err_ov_count':'ov(1, 2, 3)','err_ctor':'SI([1])','err_ctor_kw':'SI(z=1)','err_not_callable':'a(1)','err_optional':'opt(1)','err_opt_call':'ao.m()',
'index':'xs[0]','index_method':'xs[0].bit_length()','pipe':'1 |> f','pipe2':'1 |> f2(2)',
}
def prog(k,m):
    e=SH[k]
    PR='(a: A, o: SO, xs: list[int], d: dict[str, int], sb: StringBuilder, ao: A?, ca: CA, fn: (int) -> int, dt: DateTime, cl: List[int], ob: object, ex: ValueError)'
    import re
    PR='('+', '.join(q for q in PR[1:-1].replace('dict[str, int]','dict[str; int]').split(', ') if re.search(r'(?<![\w".])'+q.split(':')[0]+r'\b',e))+')'
    PR=PR.replace(';',',')
    return I+P+''.join(f'def t{i}{PR}:\n'+(f'    z = {e}\n' if k not in('meth_list','bi_print','meth_sort_key') else f'    {e}\n') for i in range(m))+'def main():\n    print(1)\n'
SUP={}
def sup(m,call,base='class B0:\n    b: int\n    def __init__(self, x: int, y: int = 1):\n        self.b = x\n    def __init__(self, x: str, y: int = 1):\n        self.b = y\n'):
    return base+''.join(f'class D{i}(B0):\n    def __init__(self):\n        {call}\n' for i in range(m))+'def main():\n    print(1)\n'
SUP['super_pos']=lambda m:sup(m,'super().__init__(1)'); SUP['super_kw']=lambda m:sup(m,'super().__init__(x=1)'); SUP['super_kw2']=lambda m:sup(m,'super().__init__(x=1, y=2)'); SUP['super_kw_bad']=lambda m:sup(m,'super().__init__(q=1)')
if __name__=='__main__':
    lst=open('sh.txt','w')
    for k in list(SH)+list(SUP):
        for m in (20,120):
            p=f's/{k}.{m}.spy'; open(p,'w').write(prog(k,m) if k in SH else SUP[k](m)); lst.write(p+'\n')
