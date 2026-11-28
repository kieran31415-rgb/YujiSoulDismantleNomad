#!/usr/bin/env python3
"""Minimal ECMA-335 metadata reader: lists types and their members with signatures.
Usage: netmeta.py <dll> <TypeName-or-substring> [more...]
       netmeta.py <dll> --find <memberName>
"""
import struct, sys

def u16(b, o): return struct.unpack_from('<H', b, o)[0]
def u32(b, o): return struct.unpack_from('<I', b, o)[0]

class PE:
    def __init__(self, path):
        self.b = open(path, 'rb').read()
        b = self.b
        pe = u32(b, 0x3c)
        nsec = u16(b, pe + 6)
        optsz = u16(b, pe + 20)
        opt = pe + 24
        magic = u16(b, opt)
        ddir = opt + (96 if magic == 0x10b else 112)
        cli_rva = u32(b, ddir + 14 * 8)
        self.secs = []
        so = opt + optsz
        for i in range(nsec):
            o = so + i * 40
            va = u32(b, o + 12); vs = u32(b, o + 8); raw = u32(b, o + 20); rs = u32(b, o + 16)
            self.secs.append((va, max(vs, rs), raw))
        cli = self.off(cli_rva)
        md_rva = u32(b, cli + 8)
        md = self.off(md_rva)
        self.md = md
        vlen = u32(b, md + 12)
        p = md + 16 + vlen
        nstreams = u16(b, p + 2)
        p += 4
        self.streams = {}
        for i in range(nstreams):
            off = u32(b, p); size = u32(b, p + 4); p += 8
            name = b''
            while b[p] != 0:
                name += bytes([b[p]]); p += 1
            p += 1
            p = (p + 3) & ~3
            self.streams[name.decode()] = (md + off, size)
        self.parse_tables()

    def off(self, rva):
        for va, sz, raw in self.secs:
            if va <= rva < va + sz:
                return rva - va + raw
        raise ValueError(hex(rva))

    def string(self, idx):
        o, _ = self.streams['#Strings']
        e = self.b.index(b'\0', o + idx)
        return self.b[o + idx:e].decode('utf-8', 'replace')

    def blob(self, idx):
        o, _ = self.streams['#Blob']
        p = o + idx
        n, p = self.cuint_at(p)
        return self.b[p:p + n]

    def cuint_at(self, p):
        b = self.b
        x = b[p]
        if x & 0x80 == 0: return x, p + 1
        if x & 0xC0 == 0x80: return ((x & 0x3f) << 8) | b[p + 1], p + 2
        return ((x & 0x1f) << 24) | (b[p + 1] << 16) | (b[p + 2] << 8) | b[p + 3], p + 4

    def parse_tables(self):
        key = '#~' if '#~' in self.streams else '#-'
        o, _ = self.streams[key]
        b = self.b
        heap = b[o + 6]
        self.sidx = 4 if heap & 1 else 2
        self.gidx = 4 if heap & 2 else 2
        self.bidx = 4 if heap & 4 else 2
        valid = struct.unpack_from('<Q', b, o + 8)[0]
        p = o + 24
        self.rows = [0] * 64
        for i in range(64):
            if valid >> i & 1:
                self.rows[i] = u32(b, p); p += 4
        S, G, B = 's', 'g', 'b'
        coded = {
            'TDOR': [2, 1, 0x1b], 'HasConst': [4, 8, 0x17], 'HCA': [6, 4, 1, 2, 8, 9, 10, 0, 14, 0x17, 0x14, 0x11, 0x1a, 0x1b, 0x20, 0x23, 0x26, 0x27, 0x28, 0x2a, 0x2c, 0x2b],
            'HFM': [4, 8], 'HDS': [2, 6, 0x20], 'MRP': [2, 1, 0x1a, 6, 0x1b], 'HS': [0x14, 0x17], 'MDOR': [6, 10],
            'MF': [4, 6], 'Impl': [0x26, 0x23, 0x27], 'CAT': [None, None, 6, 10, None], 'RS': [0, 0x1a, 0x23, 1], 'TOMD': [2, 6],
        }
        def T(n): return ('t', n)
        def C(n): return ('c', n)
        schema = {
            0x00: [2, S, G, G, G], 0x01: [C('RS'), S, S], 0x02: [4, S, S, C('TDOR'), T(4), T(6)], 0x03: [T(4)],
            0x04: [2, S, B], 0x05: [T(6)], 0x06: [4, 2, 2, S, B, T(8)], 0x07: [T(8)], 0x08: [2, 2, S], 0x09: [T(2), C('TDOR')],
            0x0a: [C('MRP'), S, B], 0x0b: [2, C('HasConst'), B], 0x0c: [C('HCA'), C('CAT'), B], 0x0d: [C('HFM'), B],
            0x0e: [2, C('HDS'), B], 0x0f: [2, 4, T(2)], 0x10: [4, T(4)], 0x11: [B], 0x12: [T(2), T(0x14)], 0x13: [T(0x14)],
            0x14: [2, S, C('TDOR')], 0x15: [T(2), T(0x17)], 0x16: [T(0x17)], 0x17: [2, S, B], 0x18: [2, T(6), C('HS')],
            0x19: [T(2), C('MDOR'), C('MDOR')], 0x1a: [S], 0x1b: [B], 0x1c: [2, C('MF'), S, T(0x1a)], 0x1d: [4, T(4)],
            0x1e: [4, 4], 0x1f: [4], 0x20: [4, 2, 2, 2, 2, 4, B, S, S], 0x21: [4], 0x22: [4, 4, 4],
            0x23: [2, 2, 2, 2, 4, B, S, S, B], 0x24: [4, T(0x23)], 0x25: [4, 4, 4, T(0x23)], 0x26: [4, S, B],
            0x27: [4, 4, S, S, C('Impl')], 0x28: [4, 4, S, C('Impl')], 0x29: [T(2), T(2)], 0x2a: [2, 2, C('TOMD'), S],
            0x2b: [C('MDOR'), B], 0x2c: [T(0x2a), C('TDOR')],
        }
        def size(col):
            if col == S: return self.sidx
            if col == G: return self.gidx
            if col == B: return self.bidx
            if isinstance(col, int): return col
            if col[0] == 't': return 4 if self.rows[col[1]] > 0xffff else 2
            tabs = coded[col[1]]
            bits = (len(tabs) - 1).bit_length()
            mx = max(self.rows[t] for t in tabs if t is not None)
            return 2 if mx < (1 << (16 - bits)) else 4
        self.tables = {}
        self.coded = coded
        for t in range(64):
            if not self.rows[t]: continue
            cols = schema[t]
            sizes = [size(c) for c in cols]
            rs = sum(sizes)
            rows = []
            for r in range(self.rows[t]):
                vals = []
                q = p
                for c, sz in zip(cols, sizes):
                    v = u16(b, q) if sz == 2 else u32(b, q)
                    q += sz
                    vals.append(v)
                rows.append(vals)
                p += rs
            self.tables[t] = rows

    def decode_coded(self, kind, v):
        tabs = self.coded[kind]
        bits = (len(tabs) - 1).bit_length()
        return tabs[v & ((1 << bits) - 1)], v >> bits

    def typedef_name(self, i):
        r = self.tables[2][i - 1]
        ns = self.string(r[2]); n = self.string(r[1])
        return (ns + '.' if ns else '') + n

    def typeref_name(self, i):
        r = self.tables[1][i - 1]
        ns = self.string(r[2]); n = self.string(r[1])
        return (ns + '.' if ns else '') + n

    def tdor_name(self, v):
        t, i = self.decode_coded('TDOR', v)
        if t == 2: return self.typedef_name(i)
        if t == 1: return self.typeref_name(i)
        return 'TypeSpec#%d' % i

    def sig_type(self, blob, p):
        e = blob[p]; p += 1
        prim = {1: 'void', 2: 'bool', 3: 'char', 4: 'sbyte', 5: 'byte', 6: 'short', 7: 'ushort', 8: 'int', 9: 'uint',
                0xa: 'long', 0xb: 'ulong', 0xc: 'float', 0xd: 'double', 0xe: 'string', 0x16: 'TypedRef', 0x18: 'IntPtr',
                0x19: 'UIntPtr', 0x1c: 'object'}
        if e in prim: return prim[e], p
        if e in (0x11, 0x12):
            v, p = self.cuint(blob, p)
            return self.tdor_name(v), p
        if e == 0x0f:
            t, p = self.sig_type(blob, p); return t + '*', p
        if e == 0x10:
            t, p = self.sig_type(blob, p); return 'ref ' + t, p
        if e == 0x1d:
            t, p = self.sig_type(blob, p); return t + '[]', p
        if e == 0x13:
            n, p = self.cuint(blob, p); return '!%d' % n, p
        if e == 0x1e:
            n, p = self.cuint(blob, p); return '!!%d' % n, p
        if e == 0x15:
            t, p = self.sig_type(blob, p)
            n, p = self.cuint(blob, p)
            args = []
            for _ in range(n):
                a, p = self.sig_type(blob, p); args.append(a)
            return '%s<%s>' % (t, ','.join(args)), p
        if e == 0x14:
            t, p = self.sig_type(blob, p)
            rank, p = self.cuint(blob, p)
            ns, p = self.cuint(blob, p)
            for _ in range(ns): _, p = self.cuint(blob, p)
            nl, p = self.cuint(blob, p)
            for _ in range(nl): _, p = self.cuint(blob, p)
            return t + '[' + ',' * (rank - 1) + ']', p
        if e in (0x1f, 0x20):
            _, p = self.cuint(blob, p)
            return self.sig_type(blob, p)
        if e == 0x45:
            return self.sig_type(blob, p)
        if e == 0x1b:
            return 'fnptr', len(blob)
        return '?%x' % e, p

    def cuint(self, blob, p):
        x = blob[p]
        if x & 0x80 == 0: return x, p + 1
        if x & 0xC0 == 0x80: return ((x & 0x3f) << 8) | blob[p + 1], p + 2
        return ((x & 0x1f) << 24) | (blob[p + 1] << 16) | (blob[p + 2] << 8) | blob[p + 3], p + 4

    def method_sig(self, bidx):
        blob = self.blob(bidx)
        p = 0
        cc = blob[p]; p += 1
        if cc & 0x10:
            _, p = self.cuint(blob, p)
        n, p = self.cuint(blob, p)
        ret, p = self.sig_type(blob, p)
        ps = []
        for _ in range(n):
            t, p = self.sig_type(blob, p); ps.append(t)
        return ret, ps, bool(cc & 0x20)

    def field_sig(self, bidx):
        blob = self.blob(bidx)
        t, _ = self.sig_type(blob, 1)
        return t

    def prop_sig(self, bidx):
        blob = self.blob(bidx)
        p = 1
        n, p = self.cuint(blob, p)
        t, p = self.sig_type(blob, p)
        return t

    def range_of(self, table, idx, col):
        rows = self.tables[table]
        start = rows[idx - 1][col]
        if idx < len(rows): end = rows[idx][col]
        else: end = self.rows[{4: 4, 5: 6}.get(col, 0)] + 1 if False else None
        return start, end

    def members(self, ti):
        tds = self.tables[2]
        r = tds[ti - 1]
        fstart = r[4]; mstart = r[5]
        fend = tds[ti][4] if ti < len(tds) else self.rows[4] + 1
        mend = tds[ti][5] if ti < len(tds) else self.rows[6] + 1
        out = []
        base = self.tdor_name(r[3]) if r[3] else ''
        for fi in range(fstart, fend):
            f = self.tables[4][fi - 1]
            flags = f[0]
            st = 'static ' if flags & 0x10 else ''
            acc = {1: 'private', 2: 'famandassem', 3: 'internal', 4: 'protected', 5: 'famorassem', 6: 'public'}.get(flags & 7, 'compiler')
            out.append('  field  %s %s%s %s' % (acc, st, self.field_sig(f[2]), self.string(f[1])))
        params = self.tables.get(8, [])
        for mi in range(mstart, mend):
            m = self.tables[6][mi - 1]
            flags = m[2]
            name = self.string(m[3])
            ret, ps, inst = self.method_sig(m[4])
            pstart = m[5]
            pend = self.tables[6][mi][5] if mi < len(self.tables[6]) else self.rows[8] + 1
            pnames = {}
            for pi in range(pstart, pend):
                pr = params[pi - 1]
                pnames[pr[1]] = (self.string(pr[2]), pr[0])
            plist = []
            for k, t in enumerate(ps):
                nm, pf = pnames.get(k + 1, ('p%d' % k, 0))
                opt = '=opt' if pf & 0x10 else ''
                plist.append('%s %s%s' % (t, nm, opt))
            acc = {1: 'private', 2: 'famandassem', 3: 'internal', 4: 'protected', 5: 'famorassem', 6: 'public'}.get(flags & 7, 'compiler')
            st = 'static ' if flags & 0x10 else ''
            virt = 'virtual ' if flags & 0x40 else ''
            out.append('  method %s %s%s%s %s(%s)' % (acc, st, virt, ret, name, ', '.join(plist)))
        # properties
        pm = self.tables.get(0x15, [])
        for k, row in enumerate(pm):
            if row[0] == ti:
                ps = row[1]
                pe = pm[k + 1][1] if k + 1 < len(pm) else self.rows[0x17] + 1
                for pi in range(ps, pe):
                    pr = self.tables[0x17][pi - 1]
                    out.append('  prop   %s %s' % (self.prop_sig(pr[2]), self.string(pr[1])))
        # nested enclosing
        return base, out

    def find_types(self, q):
        res = []
        for i in range(1, self.rows[2] + 1):
            n = self.typedef_name(i)
            short = self.string(self.tables[2][i - 1][1])
            if q == n or q == short or (q.startswith('~') and q[1:].lower() in n.lower()):
                res.append(i)
        return res

    def enclosing(self, ti):
        for row in self.tables.get(0x29, []):
            if row[0] == ti: return self.typedef_name(row[1])
        return None

def main():
    pe = PE(sys.argv[1])
    args = sys.argv[2:]
    if args and args[0] == '--find':
        name = args[1]
        for ti in range(1, pe.rows[2] + 1):
            base, mem = pe.members(ti)
            for m in mem:
                tok = m.split('(')[0].split()[-1]
                if tok == name:
                    print(pe.typedef_name(ti), '|', m.strip())
        return
    for q in args:
        for ti in pe.find_types(q):
            base, mem = pe.members(ti)
            enc = pe.enclosing(ti)
            print('TYPE %s%s : %s' % (pe.typedef_name(ti), (' (nested in %s)' % enc) if enc else '', base))
            for m in mem: print(m)

if __name__ == '__main__':
    main()
