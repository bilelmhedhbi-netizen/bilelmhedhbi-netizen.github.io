/* Modele de donnees MedicalApp (identique au format SQLite du poste Windows), fusion, calculs. */
(function (root, factory) {
  if (typeof module === 'object' && module.exports) module.exports = factory(require('./sqlite.js'), require('./rtf.js'));
  else root.Core = factory(root.SQLiteLite, root.RtfLite);
})(typeof self !== 'undefined' ? self : this, function (SQL, RTF) {
  'use strict';
  var TABLES = ['Patients', 'Consultations', 'Documents'];

  // ---- schema canonique (meme definition que MedicalApp)
  function C(name, decl, ipk) { return { name: name, decl: decl, ipk: !!ipk }; }
  var CANON = {
    Patients: [C('Id', 'INTEGER PRIMARY KEY AUTOINCREMENT', 1), C('Nom', 'TEXT NOT NULL'), C('Prenom', 'TEXT NOT NULL'), C('DateNaissance', 'TEXT'), C('Telephone', 'TEXT'), C('Antecedents', 'TEXT'), C('CreatedAt', 'TEXT NOT NULL'),
      C('Sexe', 'TEXT'), C('Creatinine', 'REAL'), C('AgeSaisi', 'INTEGER'), C('AgeSaisiLe', 'TEXT'), C('Uid', 'TEXT'), C('UpdatedAt', 'TEXT')],
    Consultations: [C('Id', 'INTEGER PRIMARY KEY AUTOINCREMENT', 1), C('PatientId', 'INTEGER NOT NULL'), C('Date', 'TEXT NOT NULL'), C('Motif', 'TEXT'), C('Notes', 'TEXT'), C('CreatedAt', 'TEXT NOT NULL'),
      C('ActeEcg', 'INTEGER DEFAULT 0'), C('ActeEchographie', 'INTEGER DEFAULT 0'), C('ActeHolter', 'INTEGER DEFAULT 0'), C('ActeBs', 'INTEGER DEFAULT 0'), C('ActeCatheter', 'INTEGER DEFAULT 0'),
      C('HonorairesEspeces', 'REAL'), C('HonorairesRemboursement', 'REAL'), C('Visite', 'INTEGER DEFAULT 0'), C('Clinique', 'TEXT'), C('Chambre', 'TEXT'),
      C('DureeHosp', 'INTEGER'), C('HospFin', 'TEXT'), C('HospDebut', 'TEXT'), C('ADistance', 'INTEGER DEFAULT 0'), C('Uid', 'TEXT'), C('UpdatedAt', 'TEXT')],
    Documents: [C('Id', 'INTEGER PRIMARY KEY AUTOINCREMENT', 1), C('PatientId', 'INTEGER NOT NULL'), C('Type', 'INTEGER NOT NULL'), C('Titre', 'TEXT NOT NULL'), C('Contenu', 'TEXT NOT NULL'), C('Date', 'TEXT NOT NULL'), C('CreatedAt', 'TEXT NOT NULL'), C('Uid', 'TEXT'), C('UpdatedAt', 'TEXT')],
    Deleted: [C('Uid', 'TEXT PRIMARY KEY'), C('Kind', 'TEXT NOT NULL'), C('DeletedAt', 'TEXT NOT NULL')],
    Meta: [C('Name', 'TEXT PRIMARY KEY'), C('Val', 'TEXT')]
  };
  var FK = { Consultations: 'FOREIGN KEY(PatientId) REFERENCES Patients(Id)', Documents: 'FOREIGN KEY(PatientId) REFERENCES Patients(Id)' };
  var DOC_TYPES = ['Ordonnance', 'Lettre', 'Échographie', "Lettre d'hospitalisation", 'Bilan', 'Profil tensionnel'];
  var PROFIL_TEXTE = '2 mesures matin et soir pendant 7 jours';
  // Colonnes ajoutees sur le PC (acte HD, controle, hospitalisation creditee) : ajoutees au schema si la base ne les a pas encore
  var PC_COLS = { Consultations: [['ActeHd', 'INTEGER DEFAULT 0'], ['Controle', 'INTEGER DEFAULT 0'], ['Creditee', 'INTEGER DEFAULT 0']],
    Documents: [['CachetCode', 'TEXT'], ['CachetHash', 'TEXT'], ['CachetAt', 'TEXT']] };
  function ensureCols(model) {
    Object.keys(PC_COLS).forEach(function (t) {
      model.extra = model.extra || {}; model.extra[t] = model.extra[t] || [];
      var have = {}; CANON[t].concat(model.extra[t]).forEach(function (c) { have[c.name.toLowerCase()] = 1; });
      PC_COLS[t].forEach(function (c) { if (!have[c[0].toLowerCase()]) { model.extra[t].push({ name: c[0], decl: c[1], ipk: false }); have[c[0].toLowerCase()] = 1; } });
    });
    return model;
  }

  function newModel() {
    return { Patients: [], Consultations: [], Documents: [], Deleted: [], Meta: {}, extra: { Patients: [], Consultations: [], Documents: [] }, seq: { Patients: 0, Consultations: 0, Documents: 0 } };
  }

  // ---- format de date de MedicalApp
  function pad(n, l) { n = String(n); while (n.length < (l || 2)) n = '0' + n; return n; }
  function nowUtc() { return new Date().toISOString().replace('Z', '0000Z'); }       // 7 decimales, comme .NET "O"
  function localIso(d) {
    d = d || new Date();
    var off = -d.getTimezoneOffset(), sg = off >= 0 ? '+' : '-', a = Math.abs(off);
    return d.getFullYear() + '-' + pad(d.getMonth() + 1) + '-' + pad(d.getDate()) + 'T' + pad(d.getHours()) + ':' + pad(d.getMinutes()) + ':' + pad(d.getSeconds()) + '.0000000' + sg + pad(Math.floor(a / 60)) + ':' + pad(a % 60);
  }
  function dateOnlyIso(ymd) { return ymd ? ymd + 'T00:00:00.0000000' : null; }
  function uid() {
    var a = new Uint8Array(16); (typeof self !== 'undefined' && self.crypto ? self.crypto : require('crypto').webcrypto).getRandomValues(a);
    return Array.prototype.map.call(a, function (b) { return pad(b.toString(16)); }).join('');
  }
  function snapshotName(d) {
    d = d || new Date();
    return d.getFullYear() + '-' + pad(d.getMonth() + 1) + '-' + pad(d.getDate()) + 'T' + pad(d.getHours()) + '-' + pad(d.getMinutes()) + '-' + pad(d.getSeconds()) + '-' + pad(d.getMilliseconds(), 3) + '.db';
  }
  var SNAP_RE = /^\d{4}-\d{2}-\d{2}T\d{2}-\d{2}-\d{2}-\d{3}\.db$/i;
  // heure locale deduite du nom, convertie en cle UTC comparable (comme le poste Windows)
  function snapshotKey(name) {
    var m = /^(\d{4})-(\d{2})-(\d{2})T(\d{2})-(\d{2})-(\d{2})-(\d{3})/.exec(name);
    return new Date(+m[1], m[2] - 1, +m[3], +m[4], +m[5], +m[6], +m[7]).toISOString().replace('Z', '0000Z');
  }

  // ---- lecture / ecriture du fichier
  function fromBytes(bytes) {
    var db = SQL.read(bytes), m = newModel();
    function rows(name) { return db.tables[name] ? db.tables[name].rows : []; }
    TABLES.forEach(function (t) {
      m[t] = rows(t);
      var known = {}; CANON[t].forEach(function (c) { known[c.name.toLowerCase()] = 1; });
      if (db.tables[t]) db.tables[t].cols.forEach(function (c) { if (!known[c.name.toLowerCase()]) m.extra[t].push({ name: c.name, decl: c.decl, ipk: false }); });
      // colonnes canoniques absentes (ancien format) : valeurs nulles
      m[t].forEach(function (r) { CANON[t].forEach(function (c) { if (r[c.name] === undefined) r[c.name] = null; }); });
      var mx = 0; m[t].forEach(function (r) { if (r.Id > mx) mx = r.Id; });
      m.seq[t] = mx;
    });
    if (db.tables.sqlite_sequence) db.tables.sqlite_sequence.rows.forEach(function (r) { if (m.seq[r.name] !== undefined && r.seq > m.seq[r.name]) m.seq[r.name] = r.seq; });
    ensureCols(m);
    m.Deleted = rows('Deleted');
    rows('Meta').forEach(function (r) { m.Meta[r.Name] = r.Val; });
    return m;
  }

  function createSql(name, cols) {
    var defs = cols.map(function (c) { return c.name + ' ' + c.decl; });
    if (FK[name]) defs.push(FK[name]);
    return 'CREATE TABLE ' + name + ' (' + defs.join(', ') + ')';
  }

  function toBytes(model, metaOverride) {
    var tabs = [];
    TABLES.forEach(function (t) {
      var cols = CANON[t].concat(model.extra[t] || []);
      tabs.push({ name: t, sql: createSql(t, cols), cols: cols, rows: model[t], autoinc: true });
    });
    tabs.push({ name: 'Deleted', sql: createSql('Deleted', CANON.Deleted), cols: CANON.Deleted, rows: model.Deleted, autoindex: ['Uid'] });
    var meta = metaOverride || model.Meta, mr = Object.keys(meta).map(function (k) { return { Name: k, Val: meta[k] }; });
    tabs.push({ name: 'Meta', sql: createSql('Meta', CANON.Meta), cols: CANON.Meta, rows: mr, autoindex: ['Name'] });
    // sqlite_sequence : on conserve les compteurs (ids jamais reutilises)
    var out = SQL.write(tabs);
    return out;
  }

  // ---- fusion ligne par ligne (meme logique que SyncService.MergeInto)
  function cmp(a, b) { a = a || ''; b = b || ''; return a < b ? -1 : a > b ? 1 : 0; }
  function nextId(model, t) { model.seq[t] = Math.max(model.seq[t] || 0, maxId(model[t])) + 1; return model.seq[t]; }
  function maxId(rows) { var m = 0; rows.forEach(function (r) { if (r.Id > m) m = r.Id; }); return m; }

  function mergeInto(local, remote) {
    var rep = { pa: 0, pu: 0, pd: 0, ca: 0, cu: 0, cd: 0, da: 0, du: 0, dd: 0, renum: 0 };
    function commonCols(t) {
      // toutes les colonnes de la ligne distante sont reprises ; les colonnes inconnues sont ajoutees au schema local
      var cols = CANON[t].map(function (c) { return c.name; }).concat((local.extra[t] || []).map(function (c) { return c.name; }));
      var rc = remote.extra && remote.extra[t] || [];
      rc.forEach(function (c) { if (cols.indexOf(c.name) < 0) { cols.push(c.name); local.extra[t].push({ name: c.name, decl: c.decl, ipk: false }); } });
      return cols.filter(function (n) { return n !== 'Id'; });
    }
    var common = {}; TABLES.forEach(function (t) { common[t] = commonCols(t); });
    function copyRow(t, r, over) {
      var o = {}; common[t].forEach(function (c) { o[c] = r[c] === undefined ? null : r[c]; });
      for (var k in over) o[k] = over[k];
      return o;
    }
    var tomb = {}; local.Deleted.forEach(function (d) { tomb[d.Uid] = d.DeletedAt; });

    // 1. suppressions faites ailleurs
    remote.Deleted.forEach(function (d) {
      if (!d.Uid || !d.Kind || TABLES.indexOf(d.Kind) < 0) return;
      var at = d.DeletedAt || '';
      var found = null; local[d.Kind].some(function (r) { if (r.Uid === d.Uid) { found = r; return true; } });
      if (found && cmp(found.UpdatedAt, at) <= 0) {
        if (d.Kind === 'Patients') {
          var pid = found.Id;
          var nc = local.Consultations.length, nd = local.Documents.length;
          local.Consultations = local.Consultations.filter(function (c) { return c.PatientId !== pid; });
          local.Documents = local.Documents.filter(function (c) { return c.PatientId !== pid; });
          rep.cd += nc - local.Consultations.length; rep.dd += nd - local.Documents.length; rep.pd++;
        } else if (d.Kind === 'Consultations') rep.cd++; else rep.dd++;
        local[d.Kind] = local[d.Kind].filter(function (r) { return r !== found; });
      }
      if (!(d.Uid in tomb) || cmp(at, tomb[d.Uid]) > 0) {
        local.Deleted = local.Deleted.filter(function (x) { return x.Uid !== d.Uid; });
        local.Deleted.push({ Uid: d.Uid, Kind: d.Kind, DeletedAt: at });
        tomb[d.Uid] = at;
      }
    });

    // 2. patients
    var idx = {}, used = {};
    local.Patients.forEach(function (r) { used[r.Id] = 1; if (r.Uid) idx[r.Uid] = r; });
    var pidMap = {};
    remote.Patients.forEach(function (r) {
      if (!r.Uid) return;
      var li = idx[r.Uid];
      if (li && li.CreatedAt === r.CreatedAt) {
        pidMap[r.Id] = li.Id;
        if (cmp(r.UpdatedAt, li.UpdatedAt) > 0) { var u = copyRow('Patients', r, {}); for (var k in u) li[k] = u[k]; rep.pu++; }
        return;
      }
      var newUid = null;
      if (li) newUid = uid();
      else if (r.Uid in tomb && cmp(tomb[r.Uid], r.UpdatedAt) >= 0) return;
      var free = r.Id > 0 && !used[r.Id];
      var id = free ? r.Id : nextId(local, 'Patients');
      if (free && id > local.seq.Patients) local.seq.Patients = id;
      if (!free) rep.renum++;
      var row = copyRow('Patients', r, newUid ? { Uid: newUid } : {}); row.Id = id;
      local.Patients.push(row); used[id] = 1; idx[row.Uid] = row; pidMap[r.Id] = id; rep.pa++;
    });

    // 3. consultations et documents
    ['Consultations', 'Documents'].forEach(function (t) {
      var ix = {}; local[t].forEach(function (r) { if (r.Uid) ix[r.Uid] = r; });
      remote[t].forEach(function (r) {
        if (!r.Uid) return;
        if (!(r.PatientId in pidMap)) return;
        var lp = pidMap[r.PatientId], li = ix[r.Uid];
        if (li && li.CreatedAt === r.CreatedAt) {
          if (cmp(r.UpdatedAt, li.UpdatedAt) > 0) { var u = copyRow(t, r, { PatientId: lp }); for (var k in u) li[k] = u[k]; if (t === 'Consultations') rep.cu++; else rep.du++; }
          return;
        }
        var newUid = null;
        if (li) newUid = uid();
        else if (r.Uid in tomb && cmp(tomb[r.Uid], r.UpdatedAt) >= 0) return;
        var row = copyRow(t, r, newUid ? { PatientId: lp, Uid: newUid } : { PatientId: lp });
        row.Id = nextId(local, t); local[t].push(row); ix[row.Uid] = row;
        if (t === 'Consultations') rep.ca++; else rep.da++;
      });
    });
    rep.changed = (rep.pa + rep.pu + rep.pd + rep.ca + rep.cu + rep.cd + rep.da + rep.du + rep.dd) > 0;
    return rep;
  }

  // ---- modifications locales (avec tampons de synchronisation)
  function stampNew(row) { row.Uid = uid(); row.UpdatedAt = nowUtc(); if (!row.CreatedAt) row.CreatedAt = nowUtc(); }
  function save(model, t, row) {
    if (!row.Id) { row.Id = nextId(model, t); stampNew(row); model[t].push(row); }
    else { row.UpdatedAt = nowUtc(); if (!row.Uid) row.Uid = uid(); }
    return row;
  }
  function tomb(model, t, row) {
    if (row.Uid) { model.Deleted = model.Deleted.filter(function (d) { return d.Uid !== row.Uid; }); model.Deleted.push({ Uid: row.Uid, Kind: t, DeletedAt: nowUtc() }); }
  }
  function remove(model, t, row) {
    if (t === 'Patients') {
      model.Consultations.filter(function (c) { return c.PatientId === row.Id; }).forEach(function (c) { tomb(model, 'Consultations', c); });
      model.Documents.filter(function (c) { return c.PatientId === row.Id; }).forEach(function (c) { tomb(model, 'Documents', c); });
      model.Consultations = model.Consultations.filter(function (c) { return c.PatientId !== row.Id; });
      model.Documents = model.Documents.filter(function (c) { return c.PatientId !== row.Id; });
    }
    tomb(model, t, row);
    model[t] = model[t].filter(function (r) { return r !== row; });
  }

  // ---- calculs
  function ymd(s) { return s ? String(s).substring(0, 10) : ''; }
  function parseYmd(s) { var m = /^(\d{4})-(\d{2})-(\d{2})/.exec(s || ''); return m ? new Date(+m[1], m[2] - 1, +m[3]) : null; }
  function fullYears(from, to) { var y = to.getFullYear() - from.getFullYear(); if (to.getMonth() < from.getMonth() || (to.getMonth() === from.getMonth() && to.getDate() < from.getDate())) y--; return Math.max(0, y); }
  function age(p, today) {
    today = today || new Date();
    var d = parseYmd(p.DateNaissance); if (d) return fullYears(d, today);
    if (p.AgeSaisi != null) { var l = parseYmd(p.AgeSaisiLe); return p.AgeSaisi + (l ? fullYears(l, today) : 0); }
    return null;
  }
  function dfg(creatUmol, ageYears, sexe) {
    if (!(creatUmol > 0) || ageYears == null || ageYears < 18 || (sexe !== 'M' && sexe !== 'F')) return null;
    var f = sexe === 'F', scr = creatUmol / 88.4, kappa = f ? 0.7 : 0.9, alpha = f ? -0.241 : -0.302, r = scr / kappa;
    return 142 * Math.pow(Math.min(r, 1), alpha) * Math.pow(Math.max(r, 1), -1.2) * Math.pow(0.9938, ageYears) * (f ? 1.012 : 1);
  }
  function stage(d) { return d >= 90 ? 'G1' : d >= 60 ? 'G2' : d >= 45 ? 'G3a' : d >= 30 ? 'G3b' : d >= 15 ? 'G4' : 'G5'; }
  function nomAffiche(p) { return (p.Nom || '').trim().toLocaleUpperCase('fr'); }
  function prenomAffiche(p) {
    var s = (p.Prenom || '').trim(), o = '';
    for (var i = 0; i < s.length; i++) o += (i === 0 || s[i - 1] === ' ' || s[i - 1] === '-') ? s[i].toLocaleUpperCase('fr') : s[i];
    return o;
  }
  function lastConsultDates(model) {
    var map = {};
    model.Consultations.forEach(function (c) {
      if (c.ADistance) return;
      var d = String(c.Date || '').substring(0, 19);
      if (!map[c.PatientId] || d > map[c.PatientId]) map[c.PatientId] = d;
    });
    return map;
  }

  return { TABLES: TABLES, CANON: CANON, DOC_TYPES: DOC_TYPES, PROFIL_TEXTE: PROFIL_TEXTE, ensureCols: ensureCols, newModel: newModel, fromBytes: fromBytes, toBytes: toBytes, mergeInto: mergeInto,
    save: save, remove: remove, nowUtc: nowUtc, localIso: localIso, dateOnlyIso: dateOnlyIso, uid: uid, snapshotName: snapshotName, snapshotKey: snapshotKey, SNAP_RE: SNAP_RE,
    ymd: ymd, parseYmd: parseYmd, age: age, dfg: dfg, stage: stage, nomAffiche: nomAffiche, prenomAffiche: prenomAffiche, lastConsultDates: lastConsultDates, RTF: RTF, cmp: cmp };
});
