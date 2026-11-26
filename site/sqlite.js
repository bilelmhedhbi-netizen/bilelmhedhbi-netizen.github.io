/* Lecture / ecriture minimale de fichiers SQLite (sans dependance). Sert a lire et ecrire les sauvegardes MedicalApp. */
(function (root, factory) {
  if (typeof module === 'object' && module.exports) module.exports = factory();
  else root.SQLiteLite = factory();
})(typeof self !== 'undefined' ? self : this, function () {
  'use strict';
  var TD = new TextDecoder('utf-8');
  var TE = new TextEncoder();

  // ------------------------------------------------------------------ LECTURE
  function readVarint(b, p) {
    var v = 0, i;
    for (i = 0; i < 8; i++) {
      var c = b[p + i];
      v = v * 128 + (c & 0x7f);
      if (!(c & 0x80)) return [v, p + i + 1];
    }
    var c9 = b[p + 8];
    v = v * 256 + c9;           // 9e octet : 8 bits (perte de precision au-dela de 2^53, sans importance ici)
    return [v, p + 9];
  }

  function decodeRecord(b, start, len) {
    var p = start, end = start + len;
    var hv = readVarint(b, p); var hdrEnd = start + hv[0]; p = hv[1];
    var types = [];
    while (p < hdrEnd) { var t = readVarint(b, p); types.push(t[0]); p = t[1]; }
    var out = [], q = hdrEnd;
    var dv = new DataView(b.buffer, b.byteOffset, b.byteLength);
    for (var i = 0; i < types.length; i++) {
      var t2 = types[i], v = null;
      if (t2 === 0) v = null;
      else if (t2 === 1) { v = dv.getInt8(q); q += 1; }
      else if (t2 === 2) { v = dv.getInt16(q); q += 2; }
      else if (t2 === 3) { v = (b[q] << 16 | b[q + 1] << 8 | b[q + 2]); if (v & 0x800000) v -= 0x1000000; q += 3; }
      else if (t2 === 4) { v = dv.getInt32(q); q += 4; }
      else if (t2 === 5) { var hi = dv.getInt16(q), lo = dv.getUint32(q + 2); v = hi * 4294967296 + lo; q += 6; }
      else if (t2 === 6) { v = Number(dv.getBigInt64(q)); q += 8; }
      else if (t2 === 7) { v = dv.getFloat64(q); q += 8; }
      else if (t2 === 8) v = 0;
      else if (t2 === 9) v = 1;
      else if (t2 >= 12 && t2 % 2 === 0) { var n = (t2 - 12) / 2; v = b.slice(q, q + n); q += n; }
      else if (t2 >= 13) { var n2 = (t2 - 13) / 2; v = TD.decode(b.subarray(q, q + n2)); q += n2; }
      out.push(v);
    }
    return out;
  }

  function Reader(buf) {
    var b = buf instanceof Uint8Array ? buf : new Uint8Array(buf);
    var hdr = String.fromCharCode.apply(null, b.subarray(0, 15));
    if (hdr !== 'SQLite format 3') throw new Error('Ce fichier n\'est pas une base SQLite.');
    var dv = new DataView(b.buffer, b.byteOffset, b.byteLength);
    var ps = dv.getUint16(16); if (ps === 1) ps = 65536;
    var usable = ps - b[20];
    var enc = dv.getUint32(56);
    if (enc !== 1 && enc !== 0) throw new Error('Encodage de base non pris en charge.');
    var nPages = Math.floor(b.length / ps);

    function pageOff(n) { return (n - 1) * ps; }

    function readCellPayload(off, size) {
      var X = usable - 35;
      if (size <= X) return b.subarray(off, off + size);
      var M = Math.floor((usable - 12) * 32 / 255) - 23;
      var K = M + ((size - M) % (usable - 4));
      var local = K <= X ? K : M;
      var out = new Uint8Array(size);
      out.set(b.subarray(off, off + local), 0);
      var got = local, next = dv.getUint32(off + local);
      while (got < size && next) {
        var po = pageOff(next);
        var take = Math.min(usable - 4, size - got);
        out.set(b.subarray(po + 4, po + 4 + take), got);
        got += take; next = dv.getUint32(po);
      }
      return out;
    }

    function walkTable(root, cb) {
      var stack = [root], seen = 0;
      while (stack.length) {
        var pn = stack.pop();
        if (++seen > nPages + 5) throw new Error('Structure de base invalide.');
        var base = pageOff(pn), hb = pn === 1 ? base + 100 : base;
        var type = b[hb], n = dv.getUint16(hb + 3);
        if (type === 0x0d) {
          for (var i = 0; i < n; i++) {
            var cp = dv.getUint16(hb + 8 + i * 2);
            var o = base + cp;
            var s = readVarint(b, o); var r = readVarint(b, s[1]);
            var payload = readCellPayload(r[1], s[0]);
            cb(r[0], decodeRecord(payload, 0, payload.length));
          }
        } else if (type === 0x05) {
          var kids = [];
          for (var j = 0; j < n; j++) {
            var cp2 = dv.getUint16(hb + 12 + j * 2);
            kids.push(dv.getUint32(base + cp2));
          }
          kids.push(dv.getUint32(hb + 8));
          for (var k = kids.length - 1; k >= 0; k--) stack.push(kids[k]);   // ordre croissant
        } else throw new Error('Page de table inattendue (type ' + type + ').');
      }
    }

    // Decoupe une liste de colonnes "a TEXT, b INTEGER DEFAULT 0, FOREIGN KEY(...)"
    function parseColumns(sql) {
      if (!sql) return [];
      var open = sql.indexOf('('); var close = sql.lastIndexOf(')');
      var body = sql.substring(open + 1, close);
      var parts = [], depth = 0, cur = '', q = null;
      for (var i = 0; i < body.length; i++) {
        var c = body[i];
        if (q) { cur += c; if (c === q) q = null; continue; }
        if (c === "'" || c === '"') { q = c; cur += c; continue; }
        if (c === '(') depth++;
        if (c === ')') depth--;
        if (c === ',' && depth === 0) { parts.push(cur.trim()); cur = ''; } else cur += c;
      }
      if (cur.trim()) parts.push(cur.trim());
      var cols = [];
      parts.forEach(function (p) {
        if (/^(FOREIGN\s+KEY|PRIMARY\s+KEY|UNIQUE|CHECK|CONSTRAINT)\b/i.test(p)) return;
        var m = /^(?:"([^"]+)"|\[([^\]]+)\]|`([^`]+)`|(\S+))\s*(.*)$/s.exec(p);
        var name = m[1] || m[2] || m[3] || m[4];
        var decl = (m[5] || '').trim();
        var dm = /\bDEFAULT\s+(-?\d+(?:\.\d+)?|'[^']*'|NULL)/i.exec(decl);
        var dflt = null;
        if (dm) { var d = dm[1]; dflt = /^'/.test(d) ? d.slice(1, -1) : (/^NULL$/i.test(d) ? null : Number(d)); }
        cols.push({ name: name, decl: decl, dflt: dflt, ipk: /INTEGER\s+PRIMARY\s+KEY/i.test(decl) });
      });
      return cols;
    }

    function readAll() {
      var master = [];
      walkTable(1, function (rowid, rec) { master.push({ type: rec[0], name: rec[1], tbl: rec[2], root: rec[3], sql: rec[4] }); });
      var tables = {};
      master.forEach(function (m) {
        if (m.type !== 'table' || !m.sql) return;
        var cols = parseColumns(m.sql);
        var rows = [];
        walkTable(m.root, function (rowid, rec) {
          var row = {};
          for (var i = 0; i < cols.length; i++) {
            var v = i < rec.length ? rec[i] : cols[i].dflt;
            row[cols[i].name] = v === undefined ? null : v;
          }
          cols.forEach(function (c) { if (c.ipk) row[c.name] = rowid; });
          rows.push(row);
        });
        tables[m.name] = { cols: cols, rows: rows, sql: m.sql };
      });
      return { tables: tables, master: master };
    }
    return { readAll: readAll };
  }

  // ------------------------------------------------------------------ ECRITURE
  function varintBytes(v) {
    if (v < 0) throw new Error('varint negatif');
    var out = [];
    if (v >= 72057594037927936) throw new Error('varint trop grand');
    var bytes = [];
    do { bytes.push(v % 128); v = Math.floor(v / 128); } while (v > 0);
    for (var i = bytes.length - 1; i >= 0; i--) out.push(bytes[i] | (i > 0 ? 0x80 : 0));
    return out;
  }

  function encodeRecord(values, decls) {
    var types = [], bodies = [];
    values.forEach(function (v, i) {
      var decl = (decls && decls[i]) || '';
      if (v === null || v === undefined) { types.push(0); bodies.push(null); return; }
      if (typeof v === 'boolean') v = v ? 1 : 0;
      if (typeof v === 'number') {
        var isReal = /^\s*(REAL|FLOAT|DOUBLE)/i.test(decl);
        if (Number.isInteger(v) && !isReal) {
          if (v === 0) { types.push(8); bodies.push(null); return; }
          if (v === 1) { types.push(9); bodies.push(null); return; }
          var a = Math.abs(v), n, t;
          if (v >= -128 && v <= 127) { n = 1; t = 1; }
          else if (v >= -32768 && v <= 32767) { n = 2; t = 2; }
          else if (v >= -8388608 && v <= 8388607) { n = 3; t = 3; }
          else if (v >= -2147483648 && v <= 2147483647) { n = 4; t = 4; }
          else if (Math.abs(v) < 140737488355328) { n = 6; t = 5; }
          else { n = 8; t = 6; }
          var buf = new Uint8Array(n), dv2 = new DataView(buf.buffer);
          if (n === 1) dv2.setInt8(0, v); else if (n === 2) dv2.setInt16(0, v); else if (n === 4) dv2.setInt32(0, v);
          else if (n === 3) { var u = v < 0 ? v + 16777216 : v; buf[0] = u >> 16 & 255; buf[1] = u >> 8 & 255; buf[2] = u & 255; }
          else if (n === 6) { var hi = Math.floor(v / 4294967296), lo = v - hi * 4294967296; dv2.setInt16(0, hi); dv2.setUint32(2, lo); }
          else dv2.setBigInt64(0, BigInt(v));
          types.push(t); bodies.push(buf); return;
        }
        var f = new Uint8Array(8); new DataView(f.buffer).setFloat64(0, v);
        types.push(7); bodies.push(f); return;
      }
      if (v instanceof Uint8Array) { types.push(12 + 2 * v.length); bodies.push(v); return; }
      var s = TE.encode(String(v)); types.push(13 + 2 * s.length); bodies.push(s);
    });
    var hdr = [];
    types.forEach(function (t) { hdr = hdr.concat(varintBytes(t)); });
    var hl = varintBytes(hdr.length + 1).length;
    var total = hl + hdr.length, bodyLen = 0;
    // la taille de l'en-tete s'auto-inclut : un octet suffit tant que l'en-tete reste court
    var hsz = hdr.length + 1; if (hsz > 127) hsz = hdr.length + 2;
    var head = varintBytes(hsz).concat(hdr);
    bodies.forEach(function (x) { if (x) bodyLen += x.length; });
    var out = new Uint8Array(head.length + bodyLen);
    out.set(head, 0);
    var p = head.length;
    bodies.forEach(function (x) { if (x) { out.set(x, p); p += x.length; } });
    return out;
  }

  function Writer(pageSize) {
    var PS = pageSize || 4096;
    var pages = [];            // index = numero de page - 1
    function newPage() { var u = new Uint8Array(PS); pages.push(u); return pages.length; }
    function pageAt(n) { return pages[n - 1]; }

    function cdivUsable() { return PS; }

    // ---- construction d'un arbre : etape 1, structure (sans numeros de pages)
    function leafCapacity(reserve) { return PS - reserve - 8; }
    function intCapacity(reserve) { return PS - reserve - 12; }

    function makeTableCell(rowid, payload) {
      var X = PS - 35;
      var hdr = varintBytes(payload.length).concat(varintBytes(rowid));
      if (payload.length <= X) return { head: hdr, local: payload, overflow: null, size: hdr.length + payload.length };
      var M = Math.floor((PS - 12) * 32 / 255) - 23;
      var K = M + ((payload.length - M) % (PS - 4));
      var localLen = K <= X ? K : M;
      return { head: hdr, local: payload.subarray(0, localLen), overflow: payload.subarray(localLen), size: hdr.length + localLen + 4, rowid: rowid };
    }

    function buildTableTree(rows, reserve) {
      // rows : [{rowid, payload}] tries par rowid
      var leaves = [], cur = null, used = 0;
      function startLeaf() { cur = { leaf: true, cells: [], max: 0 }; used = 0; leaves.push(cur); }
      startLeaf();
      rows.forEach(function (r) {
        var cell = makeTableCell(r.rowid, r.payload); cell.rowid = r.rowid;
        if (cur.cells.length && used + cell.size + 2 > leafCapacity(reserve)) startLeaf();
        cur.cells.push(cell); used += cell.size + 2; cur.max = r.rowid;
      });
      var level = leaves;
      var perInt = Math.floor(intCapacity(reserve) / 15);    // cellule max 4 + 9 octets + 2
      while (level.length > 1) {
        var m = Math.ceil(level.length / (perInt + 1)), next = [];
        var per = Math.ceil(level.length / m), i = 0;
        for (var g = 0; g < m; g++) {
          var chunk = level.slice(i, i + per); i += per;
          if (!chunk.length) break;
          next.push({ leaf: false, kids: chunk, max: chunk[chunk.length - 1].max });
        }
        level = next;
      }
      return level[0];
    }

    function indexCellSize(payload, interior) {
      var h = varintBytes(payload.length).length;
      var maxLocal = Math.floor((PS - 12) * 64 / 255) - 23;
      if (payload.length > maxLocal) throw new Error('Cle d\'index trop longue.');
      return h + payload.length + (interior ? 4 : 0);
    }

    function buildIndexTree(payloads) {
      // payloads : tries par cle.  Retourne la racine.
      var N = payloads.length;
      var maxCell = 0;
      payloads.forEach(function (p) { maxCell = Math.max(maxCell, indexCellSize(p, true) + 2); });
      var perLeaf = Math.max(3, Math.floor(leafCapacity(0) / maxCell));
      if (N <= perLeaf) return { leaf: true, index: true, cells: payloads.slice() };
      var L = Math.ceil(N / (perLeaf + 1));
      var remaining = N - (L - 1), base = Math.floor(remaining / L), extra = remaining % L;
      var children = [], seps = [], pos = 0;
      for (var l = 0; l < L; l++) {
        var sz = base + (l < extra ? 1 : 0);
        children.push({ leaf: true, index: true, cells: payloads.slice(pos, pos + sz) }); pos += sz;
        if (l < L - 1) { seps.push(payloads[pos]); pos++; }
      }
      var perInt = Math.max(3, Math.floor(intCapacity(0) / maxCell));
      while (children.length > 1) {
        var n = children.length, M = Math.ceil(n / (perInt + 1));
        var sumC = n - M, bc = Math.floor(sumC / M), ex = sumC % M;
        var nc = [], ns = [], ci = 0, si = 0;
        for (var g = 0; g < M; g++) {
          var c = bc + (g < ex ? 1 : 0);
          var kids = children.slice(ci, ci + c + 1), cs = seps.slice(si, si + c);
          nc.push({ leaf: false, index: true, kids: kids, cells: cs });
          ci += c + 1; si += c;
          if (g < M - 1) { ns.push(seps[si]); si++; }
        }
        children = nc; seps = ns;
      }
      return children[0];
    }

    // ---- etape 2 : numerotation + serialisation
    function writeTree(node, reserve, forcedPageNo) {
      if (node.leaf) {
        var pn = forcedPageNo || newPage();
        node.pageNo = pn;
        serializeLeaf(node, reserve);
        return pn;
      }
      var pageNo = forcedPageNo || newPage();
      node.pageNo = pageNo;
      node.kids.forEach(function (k) { writeTree(k, 0); });
      serializeInterior(node, reserve);
      return pageNo;
    }

    function serializeLeaf(node, reserve) {
      var pg = pageAt(node.pageNo), dv = new DataView(pg.buffer);
      var hb = reserve;
      var cells = node.cells, end = PS, ptrs = [];
      cells.forEach(function (c) {
        var bytes;
        if (node.index) {
          bytes = new Uint8Array(varintBytes(c.length).concat([])); var tmp = new Uint8Array(bytes.length + c.length); tmp.set(bytes, 0); tmp.set(c, bytes.length); bytes = tmp;
        } else {
          var ov = 0;
          if (c.overflow) ov = writeOverflow(c.overflow);
          bytes = new Uint8Array(c.head.length + c.local.length + (c.overflow ? 4 : 0));
          bytes.set(c.head, 0); bytes.set(c.local, c.head.length);
          if (c.overflow) new DataView(bytes.buffer).setUint32(c.head.length + c.local.length, ov);
        }
        end -= bytes.length; pg.set(bytes, end); ptrs.push(end);
      });
      pg[hb] = node.index ? 0x0a : 0x0d;
      dv.setUint16(hb + 1, 0); dv.setUint16(hb + 3, cells.length); dv.setUint16(hb + 5, cells.length ? end : PS); pg[hb + 7] = 0;
      ptrs.forEach(function (p, i) { dv.setUint16(hb + 8 + i * 2, p); });
      if (hb + 8 + ptrs.length * 2 > end) throw new Error('Page de feuille trop pleine.');
    }

    function serializeInterior(node, reserve) {
      var pg = pageAt(node.pageNo), dv = new DataView(pg.buffer);
      var hb = reserve, end = PS, ptrs = [];
      var nCells = node.kids.length - 1;
      for (var i = 0; i < nCells; i++) {
        var bytes;
        if (node.index) {
          var c = node.cells[i];
          var vb = varintBytes(c.length);
          bytes = new Uint8Array(4 + vb.length + c.length);
          new DataView(bytes.buffer).setUint32(0, node.kids[i].pageNo);
          bytes.set(vb, 4); bytes.set(c, 4 + vb.length);
        } else {
          var kb = varintBytes(node.kids[i].max);
          bytes = new Uint8Array(4 + kb.length);
          new DataView(bytes.buffer).setUint32(0, node.kids[i].pageNo);
          bytes.set(kb, 4);
        }
        end -= bytes.length; pg.set(bytes, end); ptrs.push(end);
      }
      pg[hb] = node.index ? 0x02 : 0x05;
      dv.setUint16(hb + 1, 0); dv.setUint16(hb + 3, nCells); dv.setUint16(hb + 5, end); pg[hb + 7] = 0;
      dv.setUint32(hb + 8, node.kids[node.kids.length - 1].pageNo);
      ptrs.forEach(function (p, i) { dv.setUint16(hb + 12 + i * 2, p); });
      if (hb + 12 + ptrs.length * 2 > end) throw new Error('Page interieure trop pleine.');
    }

    function writeOverflow(data) {
      var per = PS - 4, first = 0, prev = 0;
      for (var off = 0; off < data.length; off += per) {
        var pn = newPage(), pg = pageAt(pn);
        pg.set(data.subarray(off, off + per), 4);
        if (prev) new DataView(pageAt(prev).buffer).setUint32(0, pn); else first = pn;
        prev = pn;
      }
      return first;
    }

    function finish(masterRows) {
      return null;
    }
    return { PS: PS, newPage: newPage, pageAt: pageAt, buildTableTree: buildTableTree, buildIndexTree: buildIndexTree, writeTree: writeTree, pages: pages, writeOverflow: writeOverflow };
  }

  // tables : [{name, sql, cols:[{name,decl,ipk}], rows:[obj], autoindex: [colName]|null, autoinc:bool}]
  function write(tables, opts) {
    opts = opts || {};
    var PS = opts.pageSize || 8192;
    var W = Writer(PS);
    W.newPage();                                       // page 1 = sqlite_master, remplie a la fin
    var master = [];                                   // [type,name,tbl,root,sql]
    var seq = [];
    tables.forEach(function (t) {
      var decls = t.cols.map(function (c) { return c.decl; });
      var ipkIdx = -1; t.cols.forEach(function (c, i) { if (c.ipk) ipkIdx = i; });
      var maxId = 0;
      var entries = t.rows.map(function (r, n) {
        var rowid;
        if (ipkIdx >= 0) rowid = Number(r[t.cols[ipkIdx].name]); else rowid = n + 1;
        if (rowid > maxId) maxId = rowid;
        var vals = t.cols.map(function (c, i) { return i === ipkIdx ? null : (r[c.name] === undefined ? null : r[c.name]); });
        return { rowid: rowid, payload: encodeRecord(vals, decls) };
      });
      entries.sort(function (a, b) { return a.rowid - b.rowid; });
      var tree = W.buildTableTree(entries, 0);
      var root = W.writeTree(tree, 0);
      master.push(['table', t.name, t.name, root, t.sql]);
      if (t.autoindex && t.autoindex.length) {
        var keyCols = t.autoindex;
        var recs = t.rows.map(function (r, n) {
          var rowid = ipkIdx >= 0 ? Number(r[t.cols[ipkIdx].name]) : n + 1;
          var keys = keyCols.map(function (k) { return r[k]; });
          return { keys: keys, payload: encodeRecord(keys.concat([rowid]), null) };
        });
        recs.sort(function (a, b) {
          for (var i = 0; i < a.keys.length; i++) {
            var x = TE.encode(String(a.keys[i])), y = TE.encode(String(b.keys[i]));
            var m = Math.min(x.length, y.length);
            for (var j = 0; j < m; j++) if (x[j] !== y[j]) return x[j] - y[j];
            if (x.length !== y.length) return x.length - y.length;
          }
          return 0;
        });
        var itree = W.buildIndexTree(recs.map(function (r) { return r.payload; }));
        var iroot = W.writeTree(itree, 0);
        master.push(['index', 'sqlite_autoindex_' + t.name + '_1', t.name, iroot, null]);
      }
      if (t.autoinc) seq.push([t.name, maxId]);
    });
    if (seq.length) {
      var sqlSeq = 'CREATE TABLE sqlite_sequence(name,seq)';
      var entries2 = seq.map(function (s, i) { return { rowid: i + 1, payload: encodeRecord(s, null) }; });
      var tr = W.buildTableTree(entries2, 0), rt = W.writeTree(tr, 0);
      master.push(['table', 'sqlite_sequence', 'sqlite_sequence', rt, sqlSeq]);
    }
    // page 1
    var mEntries = master.map(function (m, i) { return { rowid: i + 1, payload: encodeRecord(m, null) }; });
    var mtree = W.buildTableTree(mEntries, 100);
    W.writeTree(mtree, 100, 1);
    var pages = W.pages;
    var out = new Uint8Array(pages.length * PS);
    pages.forEach(function (p, i) { out.set(p, i * PS); });
    var dv = new DataView(out.buffer);
    var sig = 'SQLite format 3\u0000';
    for (var i = 0; i < 16; i++) out[i] = sig.charCodeAt(i);
    dv.setUint16(16, PS === 65536 ? 1 : PS);
    out[18] = 1; out[19] = 1; out[20] = 0; out[21] = 64; out[22] = 32; out[23] = 32;
    dv.setUint32(24, 1); dv.setUint32(28, pages.length);
    dv.setUint32(32, 0); dv.setUint32(36, 0);
    dv.setUint32(40, 1); dv.setUint32(44, 4); dv.setUint32(48, 0); dv.setUint32(52, 0);
    dv.setUint32(56, 1); dv.setUint32(60, 0); dv.setUint32(64, 0); dv.setUint32(68, 0);
    dv.setUint32(92, 1); dv.setUint32(96, 3045000);
    return out;
  }

  return { read: function (buf) { return Reader(buf).readAll(); }, write: write, encodeRecord: encodeRecord };
});
