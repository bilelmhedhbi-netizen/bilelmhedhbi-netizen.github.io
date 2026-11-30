/* MedicalApp mobile : interface + stockage local + synchronisation Google Drive */
(function () {
  'use strict';
  var C = window.Core, RTF = C.RTF;
  var $ = function (s, r) { return (r || document).querySelector(s); };
  var MONTHS = ['janvier', 'février', 'mars', 'avril', 'mai', 'juin', 'juillet', 'août', 'septembre', 'octobre', 'novembre', 'décembre'];

  // ------------------------------------------------------------------ etat et stockage
  var S = { model: C.newModel(), view: 'patients', pid: null, tab: 'cons', q: '', sheet: null, honor: 'mois', syncing: false,
    vm: { mode: 0, unit: 1, anchor: today(), asc: true, sel: today() },
    hm: { unit: 1, anchor: today(), from: today(), to: today(), type: 0, empty: false, unpaid: false, monday: false, q: '', shown: 100, tip: null } };
  var cfg = loadCfg();
  function loadCfg() { try { return JSON.parse(localStorage.getItem('ma_cfg') || '{}'); } catch (e) { return {}; } }
  function saveCfg() { try { localStorage.setItem('ma_cfg', JSON.stringify(cfg)); } catch (e) { } }
  if (!cfg.phoneId) { cfg.phoneId = 'mobile-' + C.uid(); saveCfg(); }

  var idb;
  function idbOpen() {
    return new Promise(function (res, rej) {
      var r = indexedDB.open('medicalapp', 1);
      r.onupgradeneeded = function () { r.result.createObjectStore('kv'); };
      r.onsuccess = function () { res(r.result); }; r.onerror = function () { rej(r.error); };
    });
  }
  function idbGet(k) { return idbOpen().then(function (db) { return new Promise(function (res) { var q = db.transaction('kv').objectStore('kv').get(k); q.onsuccess = function () { res(q.result); }; q.onerror = function () { res(null); }; }); }); }
  function idbSet(k, v) { return idbOpen().then(function (db) { return new Promise(function (res) { var t = db.transaction('kv', 'readwrite'); t.objectStore('kv').put(v, k); t.oncomplete = res; t.onerror = res; }); }); }
  var saveTimer;
  function persist() { cfg.dirty = true; saveCfg(); clearTimeout(saveTimer); saveTimer = setTimeout(function () { idbSet('model', JSON.stringify(S.model)); }, 150); }
  function persistNow() { clearTimeout(saveTimer); return idbSet('model', JSON.stringify(S.model)); }

  // ------------------------------------------------------------------ utilitaires
  function esc(s) { return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]; }); }
  function pad(n) { return (n < 10 ? '0' : '') + n; }
  function fmtDate(s) { var m = /^(\d{4})-(\d{2})-(\d{2})/.exec(s || ''); return m ? m[3] + '/' + m[2] + '/' + m[1] : ''; }
  function fmtDT(s) { var m = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})/.exec(s || ''); return m ? m[3] + '/' + m[2] + '/' + m[1] + ' ' + m[4] + ':' + m[5] : fmtDate(s); }
  function monthLabel(s) { var m = /^(\d{4})-(\d{2})/.exec(s || ''); if (!m) return 'Sans consultation'; var l = MONTHS[+m[2] - 1]; return l.charAt(0).toUpperCase() + l.slice(1) + ' ' + m[1]; }
  function num(v) { if (v === '' || v == null) return null; var n = parseFloat(String(v).replace(',', '.').replace(/\s/g, '')); return isNaN(n) ? null : n; }
  function money(n) { return (Math.round((n || 0) * 1000) / 1000).toLocaleString('fr-FR', { maximumFractionDigits: 3 }); }
  function toast(t) { var e = $('#toast'); e.textContent = t; e.style.display = 'block'; clearTimeout(toast.t); toast.t = setTimeout(function () { e.style.display = 'none'; }, 2600); }
  function pat(id) { return S.model.Patients.filter(function (p) { return p.Id === id; })[0]; }
  function fullName(p) { return (C.nomAffiche(p) + ' ' + C.prenomAffiche(p)).trim(); }
  function initials(p) { return ((C.nomAffiche(p)[0] || '') + (C.prenomAffiche(p)[0] || '')).toUpperCase(); }

  // ------------------------------------------------------------------ navigation
  function go(view, pid) {
    var h = view === 'patient' ? '#/patient/' + pid : '#/' + view;
    if (location.hash !== h) history.pushState({ v: view, pid: pid }, '', h);
    S.view = view; S.pid = pid || null; if (view === 'patient') S.tab = 'cons';
    render(); $('#main').scrollTop = 0;
  }
  window.addEventListener('popstate', function () {
    if (S.sheet) { dismissSheet(); return; }
    route();
  });
  function route() {
    var m = /^#\/patient\/(\d+)/.exec(location.hash);
    if (m && pat(+m[1])) { S.view = 'patient'; S.pid = +m[1]; }
    else { var v = (/^#\/(\w+)/.exec(location.hash) || [])[1]; S.view = ['visites', 'documents', 'honoraires', 'reglages'].indexOf(v) >= 0 ? v : 'patients'; S.pid = null; }
    render();
  }

  // ------------------------------------------------------------------ rendu
  function render() {
    var v = S.view, html = '', title = 'MedicalApp';
    if (v === 'patients') { title = 'Patients (' + S.model.Patients.length + ')'; html = viewList(); }
    else if (v === 'patient') { var p = pat(S.pid); title = p ? fullName(p) : 'Patient'; html = p ? viewPatient(p) : '<div class="empty">Patient introuvable.</div>'; }
    else if (v === 'visites') { title = 'Visites'; html = viewVisites(); }
    else if (v === 'documents') { title = 'Documents'; html = viewDocs(); }
    else if (v === 'honoraires') { title = 'Honoraires'; html = viewHonor(); }
    else { title = 'Réglages'; html = viewSettings(); }
    var main = $('#main'), st = main.scrollTop, cw0 = $('.chartwrap'), sl = cw0 ? cw0.scrollLeft : 0;
    main.innerHTML = html;
    main.scrollTop = st;
    var cw1 = $('.chartwrap');
    if (cw1) { var ck = cw1.dataset.key; if (S.cwKey !== ck) { S.cwKey = ck; cw1.scrollLeft = Math.max(0, Math.min(+cw1.dataset.focus - cw1.clientWidth / 2, cw1.scrollWidth - cw1.clientWidth)); } else if (sl) cw1.scrollLeft = sl; }
    $('#title').textContent = title;
    $('#btnBack').style.display = v === 'patient' ? '' : 'none';
    Array.prototype.forEach.call(document.querySelectorAll('#nav button'), function (b) { b.classList.toggle('on', b.dataset.go === (v === 'patient' ? 'patients' : v)); });
    var fab = $('#fab'); if (fab) fab.remove();
    if (v === 'patients' || v === 'visites') { var f = document.createElement('button'); f.id = 'fab'; f.className = 'fab'; f.textContent = '+'; f.setAttribute('aria-label', v === 'visites' ? 'Nouvelle visite' : 'Nouveau patient'); f.onclick = function () { if (v === 'visites') newVisitSheet(S.vm.mode === 2 ? S.vm.sel : today()); else editPatient(null); }; document.body.appendChild(f); }
    $('#btnSync').classList.toggle('spin', S.syncing);
  }

  // ---- liste des patients
  function viewList() {
    var sort = cfg.sort || 'nom', q = (S.q || '').trim().toLowerCase();
    var last = C.lastConsultDates(S.model), nf = noFeesSet();
    var list = S.model.Patients.filter(function (p) {
      if (!q) return true;
      var n = (p.Nom || '').toLowerCase(), pr = (p.Prenom || '').toLowerCase();
      var qq = q.replace(/^#/, '');
      return n.indexOf(q) >= 0 || pr.indexOf(q) >= 0 || (n + ' ' + pr).indexOf(q) >= 0 || (pr + ' ' + n).indexOf(q) >= 0 || (/^\d+$/.test(qq) && String(p.Id) === qq) || (p.Telephone || '').replace(/\s/g, '').indexOf(q.replace(/\s/g, '')) >= 0 && q.length > 3;
    });
    function key(p) { return sort === 'derniere' ? (last[p.Id] || '') : (p.CreatedAt || ''); }
    if (sort === 'nom') list.sort(function (a, b) { return C.nomAffiche(a).localeCompare(C.nomAffiche(b), 'fr') || C.prenomAffiche(a).localeCompare(C.prenomAffiche(b), 'fr'); });
    else list.sort(function (a, b) { var x = key(a), y = key(b); return x < y ? 1 : x > y ? -1 : 0; });
    var h = '<div class="row" style="margin-bottom:10px"><input id="q" type="search" placeholder="Rechercher un patient" value="' + esc(S.q) + '" class="grow">' +
      '<select id="sort" style="width:auto"><option value="nom"' + (sort === 'nom' ? ' selected' : '') + '>A→Z</option><option value="derniere"' + (sort === 'derniere' ? ' selected' : '') + '>Dernière consult.</option><option value="creation"' + (sort === 'creation' ? ' selected' : '') + '>Création</option></select></div>';
    if (!list.length) return h + '<div class="empty">' + (S.model.Patients.length ? 'Aucun patient trouvé.' : 'Aucun patient pour le moment.<br>Va dans Réglages pour connecter Google Drive et synchroniser.') + '</div>';
    h += '<div class="plist">';
    var grp = null;
    list.forEach(function (p) {
      if (sort !== 'nom') { var g = monthLabel(sort === 'derniere' ? (last[p.Id] || '') : C.ymd(p.CreatedAt)); if (g !== grp) { grp = g; h += '<div class="grp">' + esc(g) + '</div>'; } }
      var a = C.age(p), sub = [];
      if (p.Sexe) sub.push(p.Sexe === 'F' ? 'F' : 'H'); if (a != null) sub.push(a + ' ans');
      if (last[p.Id]) sub.push('vu le ' + fmtDate(last[p.Id]));
      h += '<div class="item" data-open="' + p.Id + '"><div class="avatar">' + esc(initials(p)) + '</div><div class="grow"><div class="nom">' + esc(C.nomAffiche(p)) + ' <span style="font-weight:500">' + esc(C.prenomAffiche(p)) + '</span></div><div class="muted">' + esc(sub.join(' · ')) + '</div></div>' + (nf[p.Id] ? '<span class="warn" title="La dernière consultation n\'a pas d\'honoraires">!</span>' : '') + '<span class="muted">›</span></div>';
    });
    return h + '</div><div style="height:80px"></div>';
  }

  // ---- dossier patient
  function viewPatient(p) {
    var a = C.age(p), sub = [];
    if (p.Sexe) sub.push(p.Sexe === 'F' ? 'Femme' : 'Homme'); if (a != null) sub.push(a + ' ans');
    var h = '<div class="card"><div class="row"><div class="grow"><div style="font-size:19px"><b>' + esc(C.nomAffiche(p)) + '</b> ' + esc(C.prenomAffiche(p)) + '</div><div class="muted">N° ' + p.Id + (sub.length ? ' · ' + esc(sub.join(' · ')) : '') + '</div></div><button class="btn sm" data-act="editpat">Modifier</button></div>';
    if (p.Telephone) h += '<div style="margin-top:6px">☎ <a href="tel:' + esc(p.Telephone.replace(/\s/g, '')) + '">' + esc(p.Telephone) + '</a></div>';
    if (p.DateNaissance) h += '<div class="muted">Né(e) le ' + fmtDate(p.DateNaissance) + '</div>';
    if (p.Creatinine) {
      var d = C.dfg(p.Creatinine, a, p.Sexe);
      h += '<div style="margin-top:6px">Créatinine <b>' + money(p.Creatinine) + ' µmol/L</b> <span class="muted">(' + money(Math.round(p.Creatinine / 8.84 * 10) / 10) + ' mg/L)</span>' + (d != null ? ' · DFG <b>' + Math.round(d) + '</b> <span class="pill">' + C.stage(d) + '</span>' : '') + '</div>';
    }
    if (p.Antecedents) h += '<div style="margin-top:8px;white-space:pre-wrap"><span class="muted">Antécédents</span><br>' + esc(p.Antecedents) + '</div>';
    h += '</div><div class="grid2"><button class="btn pri" data-act="newcons">+ Consultation</button><button class="btn vis" data-act="newvis">+ Visite</button></div><div class="docgrid"><div><small>PRESCRIPTIONS</small><button class="btn" data-act="neword">+ Ordonnance</button><button class="btn" data-act="newbilan">+ Bilan</button></div><div><small>EXAMENS</small><button class="btn" data-act="newecho">+ Échographie</button><button class="btn" data-act="newprof">+ Profil tensionnel</button></div><div><small>COURRIERS</small><button class="btn" data-act="newdoc">+ Lettre</button><button class="btn" data-act="newhosp">+ Lettre d\'hospit.</button></div></div>';
    var cons = S.model.Consultations.filter(function (c) { return c.PatientId === p.Id; }).sort(function (x, y) { return (x.Date < y.Date ? 1 : -1) * (S.consAsc ? -1 : 1); });
    var docs = S.model.Documents.filter(function (c) { return c.PatientId === p.Id; }).sort(function (x, y) { return x.Date < y.Date ? 1 : -1; });
    h += '<div class="seg"><button data-tab="cons" class="' + (S.tab === 'cons' ? 'on' : '') + '">Consultations (' + cons.length + ')</button><button data-tab="docs" class="' + (S.tab === 'docs' ? 'on' : '') + '">Documents (' + docs.length + ')</button></div>';
    if (S.tab === 'cons') {
      if (!cons.length) h += '<div class="empty">Aucune consultation.</div>';
      var six = stayIndex(), shownStay = {};
      if (cons.length > 1) h += '<div style="text-align:right;margin:-4px 0 6px"><button class="btn sm" data-csort="1">' + (S.consAsc ? '↑ Plus ancien d\'abord' : '↓ Plus récent d\'abord') + '</button></div>';
      cons.forEach(function (c) {
        var acts = actsOf(c);
        var txt = RTF.toText(c.Notes || '');
        var sy = c.Visite ? six[c.Id] : null;
        if (sy && !shownStay[sy.key]) { shownStay[sy.key] = 1; h += stayBanner(sy); }
        h += '<div class="card" data-cons="' + c.Id + '"><div class="row"><b class="grow">' + fmtDT(c.Date) + '</b>' + (c.Visite ? '<span class="pill vis">Visite</span>' : '') + (c.ADistance ? '<span class="pill dist">À distance</span>' : '') + (c.Controle ? '<span class="pill ctrl">Contrôle</span>' : '') + '</div>';
        if (c.Visite && (c.Clinique || c.Chambre)) h += '<div class="muted">' + esc([c.Clinique, c.Chambre ? 'ch. ' + c.Chambre : ''].filter(Boolean).join(' · ')) + '</div>';
        if (txt) h += '<div class="notes">' + esc(txt) + '</div>';
        var tail = acts.map(function (x) { return '<span class="pill">' + x + '</span>'; }).join('');
        var hon = []; if (c.HonorairesEspeces) hon.push('Esp. ' + money(c.HonorairesEspeces)); if (c.HonorairesRemboursement) hon.push('Remb. ' + money(c.HonorairesRemboursement));
        h += '<div style="margin-top:4px">' + tail + (hon.length ? '<span class="muted"> ' + hon.join(' · ') + '</span>' : '') + '</div></div>';
      });
    } else {
      if (!docs.length) h += '<div class="empty">Aucun document.</div>';
      docs.forEach(function (d) {
        h += '<div class="card" data-doc="' + d.Id + '"><div class="row"><b class="grow">' + esc(d.Titre || C.DOC_TYPES[d.Type]) + '</b><span class="pill">' + esc(C.DOC_TYPES[d.Type] || 'Document') + '</span></div><div class="muted">' + fmtDate(d.Date) + '</div><div class="notes">' + esc(RTF.toText(d.Contenu || '')) + '</div></div>';
      });
    }
    return h + '<div style="height:20px"></div>';
  }

  // ---- outils de dates (chaines AAAA-MM-JJ, heure locale)
  var MS = ['janv.', 'févr.', 'mars', 'avr.', 'mai', 'juin', 'juil.', 'août', 'sept.', 'oct.', 'nov.', 'déc.'];
  var DAYS = ['dimanche', 'lundi', 'mardi', 'mercredi', 'jeudi', 'vendredi', 'samedi'];
  function ymdD(d) { return d.getFullYear() + '-' + pad(d.getMonth() + 1) + '-' + pad(d.getDate()); }
  function dOf(s) { var m = /^(\d{4})-(\d{2})-(\d{2})/.exec(s || ''); return m ? new Date(+m[1], m[2] - 1, +m[3]) : new Date(); }
  function today() { return ymdD(new Date()); }
  function addD(s, n) { var d = dOf(s); d.setDate(d.getDate() + n); return ymdD(d); }
  function monOf(s) { return addD(s, -((dOf(s).getDay() + 6) % 7)); }
  function dayDiff(a, b) { return Math.round((dOf(b) - dOf(a)) / 864e5); }
  function cap(s) { return s ? s.charAt(0).toUpperCase() + s.slice(1) : s; }
  function plural(n, a, b) { return n + ' ' + (n > 1 ? b : a); }
  function rangeOf(a, u) {
    var d = dOf(a);
    if (u === 0) { var m = monOf(a); return [m, addD(m, 6)]; }
    if (u === 2) return [d.getFullYear() + '-01-01', d.getFullYear() + '-12-31'];
    if (u === 1) return [ymdD(new Date(d.getFullYear(), d.getMonth(), 1)), ymdD(new Date(d.getFullYear(), d.getMonth() + 1, 0))];
    return ['0000-01-01', '9999-12-31'];
  }
  function shiftA(a, u, dir) {
    var d = dOf(a);
    if (u === 0) return addD(a, 7 * dir);
    if (u === 2) return ymdD(new Date(d.getFullYear() + dir, d.getMonth(), 1));
    return ymdD(new Date(d.getFullYear(), d.getMonth() + dir, 1));
  }
  function rangeLabel(a, u, r) {
    if (u === 0) { var x = dOf(r[0]), y = dOf(r[1]); return 'Semaine du ' + x.getDate() + ' ' + MS[x.getMonth()] + ' au ' + y.getDate() + ' ' + MS[y.getMonth()] + ' ' + y.getFullYear(); }
    if (u === 1) { var d = dOf(a); return cap(MONTHS[d.getMonth()]) + ' ' + d.getFullYear(); }
    if (u === 2) return String(dOf(a).getFullYear());
    return 'Toutes les dates';
  }
  function dayLabel(s) { var d = dOf(s); return cap(DAYS[d.getDay()]) + ' ' + d.getDate() + ' ' + MONTHS[d.getMonth()]; }
  function weekLabel(m) { var x = dOf(m), y = dOf(addD(m, 6)); return 'Semaine du ' + x.getDate() + ' ' + MS[x.getMonth()] + ' au ' + y.getDate() + ' ' + MS[y.getMonth()]; }
  function hhmm(s) { var m = /T(\d{2}:\d{2})/.exec(s || ''); return m ? m[1] : ''; }
  function fee(c) { return (c.HonorairesEspeces || 0) + (c.HonorairesRemboursement || 0); }
  // Actes realises (meme ordre que sur le PC)
  function actsOf(c) { var a = []; if (c.ActeEcg) a.push('ECG'); if (c.ActeEchographie) a.push('Écho'); if (c.ActeHolter) a.push('Holter'); if (c.ActeBs) a.push('BS'); if (c.ActeCatheter) a.push('Cathéter'); if (c.ActeHd) a.push('HD'); return a; }
  // Consultation a distance ou de controle sans honoraires : non affichee dans Honoraires (comme sur le PC)
  function hideIfEmpty(c) { return !c.Visite && (c.ADistance || c.Controle) && fee(c) <= 0; }
  function isMonday(c) { var d = dOf(C.ymd(c.Date)); return !!d && d.getDay() === 1; }
  // Hospitalisation de chaque visite (id de consultation -> sejour)
  function stayIndex() { var ix = {}; computeStays().forEach(function (s) { s.ids.forEach(function (id) { ix[id] = s; }); }); return ix; }
  function dt(n) { return money(n) + ' DT'; }
  function pname(id) { var p = pat(id); return p ? fullName(p) : '?'; }
  function lieu(c) { return [c.Clinique, c.Chambre ? 'ch. ' + c.Chambre : ''].filter(Boolean).join(' · '); }
  function inR(d, r) { return d >= r[0] && d <= r[1]; }
  function cmpDate(a, b) { return a.Date < b.Date ? -1 : a.Date > b.Date ? 1 : 0; }

  // Barre de periode commune (Visites / Honoraires) : choix de l'echelle et navigation
  function periodBar(k, st, units, custom) {
    var h = '';
    if (units) h += '<div class="chips">' + units.map(function (n, i) { return '<button data-pu="' + k + ':' + i + '" class="' + (st.unit === i ? 'on' : '') + '">' + n + '</button>'; }).join('') + '</div>';
    if (custom && st.unit === 3) {
      return h + '<div class="grid2"><div><label class="f" style="margin-top:0">Du</label><input id="h_from" type="date" value="' + esc(st.from) + '"></div><div><label class="f" style="margin-top:0">Au</label><input id="h_to" type="date" value="' + esc(st.to) + '"></div></div>';
    }
    if (st.unit === 3) return h;
    var r = rangeOf(st.anchor, st.unit);
    return h + '<div class="nav"><button class="btn sm" data-pn="' + k + ':-1" aria-label="Précédent">‹</button><b>' + esc(rangeLabel(st.anchor, st.unit, r)) + '</b><button class="btn sm" data-pn="' + k + ':1" aria-label="Suivant">›</button><button class="btn sm" data-pt="' + k + '">Aujourd\'hui</button></div>';
  }

  // Hospitalisations : visites consecutives dans la meme clinique, sans consultation entre elles
  function computeStays() {
    var by = {}, out = [], t = today();
    S.model.Consultations.forEach(function (c) { (by[c.PatientId] = by[c.PatientId] || []).push(c); });
    Object.keys(by).forEach(function (pid) {
      var items = by[pid].slice().sort(cmpDate), grp = [], key = '';
      function close() {
        if (!grp.length) return;
        // Une visite = une date : debut = premiere visite, fin = derniere visite
        var first = grp[0], last = grp[grp.length - 1];
        var start = C.ymd(first.Date), e = C.ymd(last.Date);
        var ongoing = start <= t && dayDiff(e, t) <= 1;
        out.push({ pid: +pid, key: pid + ':' + first.Id, ids: grp.map(function (v) { return v.Id; }), creditee: grp.every(function (v) { return !!v.Creditee; }), clinique: (first.Clinique || '').trim(), chambre: (last.Chambre || '').trim(), start: start, end: e, visits: grp.length, ongoing: ongoing, total: grp.reduce(function (s, v) { return s + fee(v); }, 0) });
        grp = [];
      }
      items.forEach(function (v) {
        if (!v.Visite) return;
        var k = (v.Clinique || '').trim().toLowerCase();
        // Meme hospitalisation : visite au plus 1 jour apres la precedente, meme clinique
        var suit = grp.length && dayDiff(C.ymd(grp[grp.length - 1].Date), C.ymd(v.Date)) <= 1 && (!k || !key || k === key);
        if (suit) { grp.push(v); if (!key) key = k; } else { close(); grp.push(v); key = k; }
      });
      close();
    });
    return out.sort(function (a, b) { return a.start < b.start ? 1 : a.start > b.start ? -1 : 0; });
  }

  // Patients dont la derniere consultation n'a aucun honoraire saisi (sauf consultation a distance)
  function noFeesSet() {
    var last = {}, set = {};
    S.model.Consultations.forEach(function (c) { var o = last[c.PatientId]; if (!o || c.Date > o.Date || (c.Date === o.Date && c.Id > o.Id)) last[c.PatientId] = c; });
    Object.keys(last).forEach(function (k) { var c = last[k]; if (c.HonorairesEspeces == null && c.HonorairesRemboursement == null && !c.ADistance && !c.Controle) set[k] = 1; });
    return set;
  }

  // ---- visites
  function visitRow(c) {
    var f = fee(c);
    return '<div class="card vrow" data-cons="' + c.Id + '"><div class="row"><div class="tm">' + hhmm(c.Date) + '</div><div class="grow"><b>' + esc(pname(c.PatientId)) + '</b>' +
      (lieu(c) ? '<div class="muted">' + esc(lieu(c)) + '</div>' : '') + '</div>' +
      (f > 0 ? '<b class="amt">' + dt(f) + '</b>' : '') + '</div></div>';
  }
  function stayCard(s) {
    var days = dayDiff(s.start, s.end) + 1;
    return '<div class="card" data-open="' + s.pid + '"><div class="row"><b class="grow">' + esc(pname(s.pid)) + '</b>' + (s.ongoing ? '<span class="pill ong">En cours</span>' : '') + credBtn(s) + '</div>' +
      (s.clinique || s.chambre ? '<div class="muted">' + esc([s.clinique, s.chambre ? 'ch. ' + s.chambre : ''].filter(Boolean).join(' · ')) + '</div>' : '') +
      '<div class="row" style="margin-top:4px"><div class="grow">du ' + fmtDate(s.start) + ' au ' + fmtDate(s.end) + '<div class="muted">' + plural(days, 'jour', 'jours') + ' · ' + plural(s.visits, 'visite', 'visites') + '</div></div>' +
      (s.total > 0 ? '<b class="amt">Total : ' + dt(s.total) + '</b>' : '') + '</div></div>';
  }
  function credBtn(s) { return '<button class="pill cred' + (s.creditee ? ' on' : '') + '" data-cred="' + s.ids.join(',') + '">' + (s.creditee ? '✓ Créditée' : 'Non créditée') + '</button>'; }
  // Bandeau d'hospitalisation dans le dossier patient (au-dessus de la visite la plus recente du sejour)
  function stayBanner(s) {
    return '<div class="staybn"><div class="row"><b class="grow">Hospitalisation' + (s.clinique ? ' · ' + esc(s.clinique) : '') + '</b>' + credBtn(s) + '</div>' +
      '<div class="muted">' + (s.start === s.end ? 'le ' + fmtDate(s.start) : 'du ' + fmtDate(s.start) + ' au ' + fmtDate(s.end)) + ' · ' + plural(s.visits, 'visite', 'visites') + (s.visits >= 2 && s.total > 0 ? ' · <b>Honoraires : ' + dt(s.total) + '</b>' : '') + '</div></div>';
  }
  function viewVisites() {
    var v = S.vm, h = '<div class="seg">' + ['Visites', 'Hospitalisations', 'Calendrier'].map(function (n, i) { return '<button data-vmode="' + i + '" class="' + (v.mode === i ? 'on' : '') + '">' + n + '</button>'; }).join('') + '</div>';
    if (v.mode === 2) return h + viewCalendar();
    h += periodBar('v', v, ['Semaine', 'Mois', 'Année', 'Tout']);
    var r = rangeOf(v.anchor, v.unit), sortBtn = '<button class="btn sm" data-vsort="1">' + (v.asc ? '↑ Plus anciennes d\'abord' : '↓ Plus récentes d\'abord') + '</button>';
    var body = '', summary = '';
    if (v.mode === 0) {
      var rows = S.model.Consultations.filter(function (c) { return c.Visite && inR(C.ymd(c.Date), r); }).sort(cmpDate);
      if (!v.asc) rows.reverse();
      var pats = {}, tot = 0; rows.forEach(function (c) { pats[c.PatientId] = 1; tot += fee(c); });
      summary = plural(rows.length, 'visite', 'visites') + ' · ' + plural(Object.keys(pats).length, 'patient', 'patients') + ' · ' + dt(tot);
      function gk(c) { var d = C.ymd(c.Date); return v.unit === 0 ? d : v.unit === 1 ? monOf(d) : d.substring(0, 7); }
      function gl(k) { return v.unit === 0 ? dayLabel(k) : v.unit === 1 ? weekLabel(k) : cap(MONTHS[+k.substring(5, 7) - 1]) + ' ' + k.substring(0, 4); }
      var groups = [];
      rows.forEach(function (c) { var k = gk(c), g = groups[groups.length - 1]; if (!g || g.k !== k) { g = { k: k, rows: [] }; groups.push(g); } g.rows.push(c); });
      groups.forEach(function (g) {
        var gt = g.rows.reduce(function (s, c) { return s + fee(c); }, 0);
        body += '<div class="grp">' + esc(gl(g.k)) + ' · ' + plural(g.rows.length, 'visite', 'visites') + (gt > 0 ? ' · ' + dt(gt) : '') + '</div>' + g.rows.map(visitRow).join('');
      });
      if (!rows.length) body = '<div class="empty">Aucune visite sur cette période.</div>';
    } else {
      var stays = computeStays().filter(function (s) { return s.end >= r[0] && s.start <= r[1]; });
      stays.sort(function (a, b) { return a.start < b.start ? -1 : a.start > b.start ? 1 : 0; });
      if (!v.asc) stays.reverse();
      var on = stays.filter(function (s) { return s.ongoing; }).length, st = stays.reduce(function (s, x) { return s + x.total; }, 0);
      summary = plural(stays.length, 'hospitalisation', 'hospitalisations') + (on ? ' · ' + on + ' en cours' : '') + ' · ' + dt(st);
      var cur = null;
      stays.forEach(function (s) {
        if (v.unit >= 2) { var k = s.start.substring(0, 7); if (k !== cur) { cur = k; body += '<div class="grp">' + esc(cap(MONTHS[+k.substring(5, 7) - 1]) + ' ' + k.substring(0, 4)) + '</div>'; } }
        body += stayCard(s);
      });
      if (!stays.length) body = '<div class="empty">Aucune hospitalisation sur cette période.</div>';
    }
    return h + '<div class="row" style="margin:4px 0 6px"><span class="muted grow">' + esc(summary) + '</span>' + sortBtn + '</div>' + body + '<div style="height:80px"></div>';
  }
  function viewCalendar() {
    var v = S.vm, a = dOf(v.anchor), y = a.getFullYear(), m = a.getMonth(), first = new Date(y, m, 1);
    var off = (first.getDay() + 6) % 7, nd = new Date(y, m + 1, 0).getDate(), weeks = Math.ceil((off + nd) / 7), start = addD(ymdD(first), -off);
    var vis = S.model.Consultations.filter(function (c) { return c.Visite; }), cnt = {};
    vis.forEach(function (c) { var d = C.ymd(c.Date); cnt[d] = (cnt[d] || 0) + 1; });
    var h = periodBar('v', { unit: 1, anchor: v.anchor }, null);
    h += '<div class="cal">' + ['L', 'M', 'M', 'J', 'V', 'S', 'D'].map(function (n) { return '<div class="dh">' + n + '</div>'; }).join('');
    var t = today();
    for (var i = 0; i < weeks * 7; i++) {
      var d = addD(start, i), n = cnt[d] || 0, inM = dOf(d).getMonth() === m;
      h += '<button class="d' + (inM ? '' : ' out') + (d === v.sel ? ' sel' : '') + (d === t ? ' today' : '') + '" data-vday="' + d + '"><span>' + dOf(d).getDate() + '</span>' + (n ? '<i>' + n + '</i>' : '') + '</button>';
    }
    h += '</div>';
    var day = v.sel, rows = vis.filter(function (c) { return C.ymd(c.Date) === day; }).sort(cmpDate);
    var tot = rows.reduce(function (s, c) { return s + fee(c); }, 0);
    h += '<div class="card" style="margin-top:12px"><div class="row"><b class="grow">' + esc(dayLabel(day)) + '</b><span class="muted">' + plural(rows.length, 'visite', 'visites') + (tot > 0 ? ' · ' + dt(tot) : '') + '</span></div>' +
      '<button class="btn pri" data-act="vnew" style="width:100%;margin-top:10px">+ Ajouter une visite ce jour</button></div>';
    h += rows.map(visitRow).join('');
    var cov = computeStays().filter(function (s) { return s.start <= day && day <= s.end; });
    if (cov.length) h += '<div class="grp">Hospitalisés ce jour (' + cov.length + ')</div>' + cov.map(stayCard).join('');
    return h + '<div style="height:80px"></div>';
  }

  // Nouvelle visite : choix de la date et du patient (existant ou nouveau)
  function newVisitSheet(day) {
    var h = '<h2>Nouvelle visite</h2><label class="f">Date</label><input id="nv_date" type="date" value="' + esc(day || today()) + '">' +
      '<label class="f">Patient</label><input id="nv_q" type="search" placeholder="Rechercher un patient" autocomplete="off"><div id="nv_list" class="plist" style="margin-top:8px"></div>' +
      '<div style="margin-top:10px"><button class="btn" data-act="nvnew" style="width:100%">+ Nouveau patient</button></div>' +
      '<div id="nv_new" style="display:none"><div class="grid2"><div><label class="f">Nom</label><input id="nv_nom" autocapitalize="characters"></div><div><label class="f">Prénom</label><input id="nv_prenom" autocapitalize="words"></div></div>' +
      '<button class="btn pri" data-act="nvcreate" style="width:100%;margin-top:10px">Créer le patient et continuer</button></div>' +
      '<div style="margin-top:12px"><button class="btn" id="b_cancel" style="width:100%">Annuler</button></div>';
    openSheet(h, {});
    $('#b_cancel').onclick = function () { closeSheet(true); };
    fillNv();
  }
  function fillNv() {
    var q = (val('nv_q') || '').trim().toLowerCase(), box = $('#nv_list'); if (!box) return;
    var last = C.lastConsultDates(S.model);
    var list = S.model.Patients.filter(function (p) {
      if (!q) return true;
      var n = (p.Nom || '').toLowerCase(), pr = (p.Prenom || '').toLowerCase();
      return n.indexOf(q) >= 0 || pr.indexOf(q) >= 0 || (n + ' ' + pr).indexOf(q) >= 0 || (pr + ' ' + n).indexOf(q) >= 0 || String(p.Id) === q.replace(/^#/, '');
    }).sort(function (a, b) { var x = last[a.Id] || '', y = last[b.Id] || ''; return x < y ? 1 : x > y ? -1 : 0; });
    var shown = list.slice(0, 30);
    box.innerHTML = shown.map(function (p) { return '<div class="item" data-nvp="' + p.Id + '"><div class="avatar">' + esc(initials(p)) + '</div><div class="grow"><div class="nom">' + esc(C.nomAffiche(p)) + ' <span style="font-weight:500">' + esc(C.prenomAffiche(p)) + '</span></div></div><span class="muted">›</span></div>'; }).join('') +
      (list.length > 30 ? '<div class="muted" style="padding:8px">' + (list.length - 30) + ' autres : précise la recherche.</div>' : '') + (list.length ? '' : '<div class="muted" style="padding:8px">Aucun patient trouvé.</div>');
  }
  function pickVisitPatient(pid) {
    var day = val('nv_date') || today();
    closeSheet(true);
    setTimeout(function () { editCons(null, pid, true, day); }, 120);
  }
  function createVisitPatient() {
    var nom = val('nv_nom').trim(), prenom = val('nv_prenom').trim();
    if (!nom || !prenom) { toast('Nom et prénom obligatoires'); return; }
    var p = { Nom: nom, Prenom: prenom, Sexe: null }; C.save(S.model, 'Patients', p); persist();
    pickVisitPatient(p.Id);
  }

  // ---- honoraires
  function honorData() {
    var s = S.hm, r = s.unit === 3 ? [s.from <= s.to ? s.from : s.to, s.from <= s.to ? s.to : s.from] : rangeOf(s.anchor, s.unit);
    var per = S.model.Consultations.filter(function (c) { return inR(C.ymd(c.Date), r) && !hideIfEmpty(c) && (!s.monday || isMonday(c)); });
    var span = dayDiff(r[0], r[1]) + 1;
    var pr = s.unit === 3 ? [addD(r[0], -span), addD(r[0], -1)] : rangeOf(shiftA(s.anchor, s.unit, -1), s.unit);
    var prevTotal = S.model.Consultations.filter(function (c) { return inR(C.ymd(c.Date), pr) && (!s.monday || isMonday(c)); }).reduce(function (t, c) { return t + fee(c); }, 0);
    var mode = s.unit <= 1 ? 'j' : s.unit === 2 ? 'm' : (span <= 45 ? 'j' : span <= 370 ? 'm' : 'a');
    var bins = [], i, d;
    if (mode === 'j') { for (d = r[0], i = 0; d <= r[1] && i < 400; d = addD(d, 1), i++) bins.push(d); }
    else if (mode === 'm') { var y = +r[0].substring(0, 4), mo = +r[0].substring(5, 7) - 1, endK = r[1].substring(0, 7); for (i = 0; i < 400; i++) { var k = ymdD(new Date(y, mo + i, 1)).substring(0, 7); if (k > endK) break; bins.push(k); } }
    else { for (var yy = +r[0].substring(0, 4); yy <= +r[1].substring(0, 4); yy++) bins.push(String(yy)); }
    var groups = {};
    bins.forEach(function (k) { groups[k] = { k: k, esp: 0, remb: 0, vis: 0, vn: 0, n: 0 }; });
    per.forEach(function (c) {
      var dd = C.ymd(c.Date), k = mode === 'j' ? dd : mode === 'm' ? dd.substring(0, 7) : dd.substring(0, 4), g = groups[k]; if (!g) return;
      var e = c.HonorairesEspeces || 0, rb = c.HonorairesRemboursement || 0; g.n++;
      if (c.Visite) { g.vis += e + rb; g.vn++; } else { g.esp += e; g.remb += rb; }
    });
    return { s: s, r: r, per: per, prevTotal: prevTotal, mode: mode, bins: bins, groups: groups };
  }
  function binLabel(k, mode) {
    if (mode === 'j') return cap(DAYS[dOf(k).getDay()]) + ' ' + dOf(k).getDate() + ' ' + MONTHS[dOf(k).getMonth()] + ' ' + k.substring(0, 4);
    if (mode === 'm') return cap(MONTHS[+k.substring(5, 7) - 1]) + ' ' + k.substring(0, 4);
    return k;
  }
  function tipHtml(g, mode) {
    if (!g) return '<div class="muted">Touchez une barre pour voir le détail.</div>';
    var h = '<b>' + esc(binLabel(g.k, mode)) + '</b>';
    if (!g.n) return h + '<div class="muted">Aucun acte</div>';
    function line(c, n, v) { return '<div class="tl"><i style="background:' + c + '"></i><span class="grow">' + n + '</span><b>' + dt(v) + '</b></div>'; }
    return h + line('var(--esp)', 'Espèces', g.esp) + line('var(--remb)', 'Remboursement', g.remb) + line('var(--vis)', 'Visites' + (g.vn ? ' (' + g.vn + ')' : ''), g.vis) +
      '<div class="tl tt"><span class="grow">Total</span><b>' + dt(g.esp + g.remb + g.vis) + '</b></div><div class="muted">' + plural(g.n, 'acte', 'actes') + '</div>';
  }
  function viewHonor() {
    var D = honorData(), s = D.s, per = D.per;
    var total = 0, cT = 0, vT = 0, cN = 0, vN = 0, cE = 0, cR = 0, vE = 0, vR = 0, sans = 0;
    per.forEach(function (c) {
      var e = c.HonorairesEspeces || 0, rb = c.HonorairesRemboursement || 0, f = e + rb; total += f; if (f <= 0) sans++;
      if (c.Visite) { vN++; vT += f; vE += e; vR += rb; } else { cN++; cT += f; cE += e; cR += rb; }
    });
    var delta = '';
    if (D.prevTotal > 0) { var pct = Math.round((total - D.prevTotal) / D.prevTotal * 100); delta = '<div class="dl ' + (pct >= 0 ? 'up' : 'down') + '">' + (pct >= 0 ? '▲ +' : '▼ ') + pct + ' % par rapport à la période précédente</div>'; }
    else if (total > 0) delta = '<div class="dl">Aucune recette sur la période précédente</div>';
    var h = periodBar('h', s, ['Semaine', 'Mois', 'Année', 'Perso'], true).replace('</div>', '<button data-hmon="1" class="' + (s.monday ? 'on' : '') + '">Lundi</button></div>');
    var unpaid = per.filter(function (c) { return c.Visite && !c.Creditee && fee(c) > 0; }), unpaidT = unpaid.reduce(function (t, c) { return t + fee(c); }, 0);
    h += '<div class="kpis"><div class="kpi big"><small>Recettes de la période</small><b>' + dt(total) + '</b>' + delta + '<small style="margin-top:2px">' + plural(per.length, 'acte', 'actes') + (sans ? ' · ' + sans + ' sans montant' : '') + (s.monday ? ' · lundis uniquement' : '') + '</small></div>' +
      '<div class="kpi"><small>Consultations (' + cN + ')</small><b>' + money(cT) + '</b><small>Esp. ' + money(cE) + ' · Remb. ' + money(cR) + '</small></div>' +
      '<div class="kpi"><small>Visites (' + vN + ')</small><b>' + money(vT) + '</b><small>Esp. ' + money(vE) + ' · Remb. ' + money(vR) + '</small>' +
      (unpaid.length ? '<small class="unpaid" data-hunpaid="on">Non soldé : ' + dt(unpaidT) + ' · ' + plural(unpaid.length, 'visite', 'visites') + '</small>' : (vN ? '<small>Tout est soldé</small>' : '')) + '</div></div>';
    // graphique
    var bins = D.bins, n = bins.length, avail = Math.min(window.innerWidth || 380, 760) - 56, gap = n <= 12 ? 8 : 4;
    var bw = n <= 12 ? Math.max(14, Math.min(40, Math.floor(avail / n) - gap)) : n <= 31 ? 22 : 12, H = 170, W = Math.max(300, n * (bw + gap) + 10);
    var max = 0; bins.forEach(function (k) { var g = D.groups[k]; max = Math.max(max, g.esp + g.remb + g.vis); });
    var step = Math.max(1, Math.ceil((n <= 12 && bw < 30 ? 40 : 34) / (bw + gap))), lastIdx = 0;
    bins.forEach(function (k, i) { var g = D.groups[k]; if (g.esp + g.remb + g.vis > 0) lastIdx = i; });
    var svg = '<svg width="' + W + '" height="' + (H + 30) + '" role="img" aria-label="Recettes">';
    if (max <= 0) svg += '<text x="' + (W / 2) + '" y="' + (H / 2) + '" text-anchor="middle" fill="currentColor" opacity=".6" font-size="13">Aucune recette sur cette période</text>';
    bins.forEach(function (k, i) {
      var g = D.groups[k], x = 6 + i * (bw + gap), y = H, sel = s.tip === k;
      if (sel) svg += '<rect x="' + (x - gap / 2) + '" y="0" width="' + (bw + gap) + '" height="' + (H + 4) + '" rx="4" fill="currentColor" opacity=".08"/>';
      if (max > 0) [['esp', 'var(--esp)'], ['remb', 'var(--remb)'], ['vis', 'var(--vis)']].forEach(function (c) { var hh = g[c[0]] / max * (H - 18); if (hh <= 0) return; y -= hh; svg += '<rect x="' + x + '" y="' + y + '" width="' + bw + '" height="' + hh + '" rx="3" fill="' + c[1] + '"/>'; });
      if (i % step === 0) { var lab = D.mode === 'j' ? k.substring(8) + '/' + k.substring(5, 7) : D.mode === 'm' ? MS[+k.substring(5, 7) - 1].replace('.', '') + (i === 0 || k.substring(5, 7) === '01' ? ' ' + k.substring(2, 4) : '') : k; svg += '<text x="' + Math.max(x + bw / 2, 20) + '" y="' + (H + 16) + '" font-size="10" text-anchor="middle" fill="currentColor" opacity=".7">' + lab + '</text>'; }
      svg += '<rect data-bar="' + k + '" x="' + (x - gap / 2) + '" y="0" width="' + (bw + gap) + '" height="' + (H + 4) + '" fill="transparent" style="cursor:pointer"><title>' + esc(binLabel(k, D.mode) + ' : ' + dt(g.esp + g.remb + g.vis)) + '</title></rect>';
    });
    svg += '</svg>';
    h += '<div class="card"><div class="row" style="margin-bottom:6px"><b class="grow">Recettes par ' + (D.mode === 'j' ? 'jour' : D.mode === 'm' ? 'mois' : 'année') + '</b></div><div class="chartwrap" data-key="' + s.unit + s.anchor + s.from + s.to + '" data-focus="' + (6 + lastIdx * (bw + gap)) + '">' + svg + '</div>' +
      '<div class="legend"><span><i style="background:var(--esp)"></i>Espèces</span><span><i style="background:var(--remb)"></i>Remboursement</span><span><i style="background:var(--vis)"></i>Visites</span></div>' +
      '<div class="tip">' + tipHtml(s.tip ? D.groups[s.tip] : null, D.mode) + '</div></div>';
    // detail
    var q = (s.q || '').trim().toLowerCase(), tokens = q.split(/\s+/).filter(Boolean);
    var rows = per.filter(function (c) {
      if (s.type === 1 && c.Visite) return false; if (s.type === 2 && !c.Visite) return false;
      if (s.empty && fee(c) > 0) return false;
      if (s.unpaid && !(c.Visite && !c.Creditee && fee(c) > 0)) return false;
      if (tokens.length) { var nm = pname(c.PatientId).toLowerCase(); for (var i = 0; i < tokens.length; i++) if (nm.indexOf(tokens[i]) < 0) return false; }
      return true;
    }).sort(cmpDate).reverse();
    var sum = rows.reduce(function (t, c) { return t + fee(c); }, 0);
    h += '<div class="row" style="margin:16px 0 4px"><b class="grow" style="font-size:17px">' + (s.unpaid ? 'Visites non soldées' : s.empty ? 'Actes sans montant' : 'Détail des actes') + '</b></div><div class="muted" style="margin-bottom:8px">' + plural(rows.length, 'acte', 'actes') + (rows.length ? ' · ' + dt(sum) : '') + '</div>';
    h += '<div class="chips">' + [['Tout', 0], ['Consultations', 1], ['Visites', 2]].map(function (x) { return '<button data-htype="' + x[1] + '" class="' + (s.type === x[1] ? 'on' : '') + '">' + x[0] + '</button>'; }).join('') + '<button data-hempty="1" class="' + (s.empty ? 'on' : '') + '">Sans montant</button><button data-hunpaid="1" class="' + (s.unpaid ? 'on' : '') + '">Non soldées</button></div>';
    h += '<input id="hq" type="search" placeholder="Rechercher un patient" value="' + esc(s.q) + '" style="margin-bottom:6px">';
    if (!rows.length) return h + '<div class="empty">' + (s.unpaid ? 'Aucune visite non soldée sur cette période.' : s.empty ? 'Aucun acte sans montant sur cette période.' : 'Aucun acte sur cette période.') + '</div>';
    var six = stayIndex(), stayRows = {};
    rows.forEach(function (c) { var sy = c.Visite ? six[c.Id] : null; if (sy) stayRows[sy.key] = (stayRows[sy.key] || 0) + 1; });
    var shown = 0, curDay = null;
    for (var i = 0; i < rows.length && shown < s.shown; i++) {
      var c = rows[i], d = C.ymd(c.Date);
      if (d !== curDay) { curDay = d; var dayRows = rows.filter(function (x) { return C.ymd(x.Date) === d; }); h += '<div class="grp">' + esc(dayLabel(d)) + ' · ' + plural(dayRows.length, 'acte', 'actes') + ' · ' + dt(dayRows.reduce(function (t, x) { return t + fee(x); }, 0)) + '</div>'; }
      var f = fee(c), e = c.HonorairesEspeces || 0, rb = c.HonorairesRemboursement || 0;
      var acts = actsOf(c), sy = c.Visite ? six[c.Id] : null;
      var sub = []; if (c.Visite) sub.push(lieu(c) ? 'Visite · ' + lieu(c) : 'Visite'); if (c.ADistance) sub.push('À distance'); if (c.Controle) sub.push('Contrôle'); if (acts.length) sub.push(acts.join(', '));
      h += '<div class="card vrow ' + (c.Visite ? 'kv' : 'kc') + '" data-cons="' + c.Id + '"><div class="row"><div class="tm">' + hhmm(c.Date) + '</div><div class="grow"><b>' + esc(pname(c.PatientId)) + '</b>' + (sub.length ? '<div class="muted">' + esc(sub.join(' · ')) + '</div>' : '') +
        (sy && stayRows[sy.key] >= 2 ? '<div class="stayt">Hospitalisation : ' + dt(sy.total) + ' · ' + plural(sy.visits, 'visite', 'visites') + '</div>' : '') + '</div>' +
        (f > 0 ? '<div class="amt"><b>' + dt(f) + '</b><div class="muted" style="font-size:12px">' + (e ? 'Esp. ' + money(e) : '') + (e && rb ? ' · ' : '') + (rb ? 'Remb. ' + money(rb) : '') + '</div>' +
          (c.Visite ? '<div class="' + (c.Creditee ? 'muted' : 'unpaid') + '" style="font-size:12px;text-decoration:underline dotted" data-cred="' + (sy ? sy.ids.join(',') : c.Id) + '">' + (c.Creditee ? 'Soldée' : 'Non soldée') + '</div>' : '') + '</div>' : '<b class="amt" style="color:var(--danger)">Sans montant</b>') + '</div></div>';
      shown++;
    }
    if (shown < rows.length) h += '<div style="text-align:center;margin-top:8px"><button class="btn" data-hmore="1">Afficher plus (' + (rows.length - shown) + ' restants)</button></div>';
    return h + '<div style="height:20px"></div>';
  }

  // ---- documents sans patient (ordonnance, certificats, courrier) : generation et impression / PDF
  var IMG = {};
  var DOCM = [
    { id: 'ord', name: 'Ordonnance', ico: '💊', title: 'ORDONNANCE', label: 'Prescription (un médicament par ligne)', ph: 'Ex. : Amoxicilline 1 g : 1 cp matin et soir pendant 7 jours', body: function () { return ''; } },
    { id: 'cm', name: 'Certificat médical', ico: '📄', title: 'CERTIFICAT MÉDICAL', label: 'Texte du certificat', body: function (f) { return 'Je soussigné(e), ' + medName() + ', certifie avoir examiné ce jour ' + who(f) + ' et avoir constaté :\n\n………………………………………\n\nCe certificat est établi à la demande de l\'intéressé(e) et remis en main propre pour servir et valoir ce que de droit.'; } },
    { id: 'repos', name: 'Certificat de repos', ico: '🛏️', title: 'CERTIFICAT MÉDICAL', label: 'Texte du certificat', extra: 'repos', body: function (f) { var n = f.jours || '…'; return 'Je soussigné(e), ' + medName() + ', certifie que l\'état de santé de ' + who(f) + ' nécessite un repos de ' + n + ' jour' + (+n > 1 ? 's' : '') + (f.debut ? ' à compter du ' + fmtDate(f.debut) : '') + ', sauf complication.\n\nCe certificat est établi à la demande de l\'intéressé(e) pour servir et valoir ce que de droit.'; } },
    { id: 'lettre', name: 'Lettre à un confrère', ico: '✉️', title: '', label: 'Texte de la lettre', body: function (f) { return 'Cher confrère,\n\nJe vous adresse ' + who(f) + ' pour :\n\n………………………………………\n\nAntécédents et traitement actuel :\n\n………………………………………\n\nJe vous remercie de votre prise en charge et reste à votre disposition.\n\nConfraternellement.'; } },
    { id: 'bilan', name: 'Demande de bilan', ico: '🧪', title: 'DEMANDE D\'EXAMENS', label: 'Examens demandés (un par ligne)', ph: 'Ex. : NFS, créatininémie, glycémie à jeun, bilan lipidique', body: function () { return ''; } },
    { id: 'profil', name: 'Profil tensionnel', ico: '🩺', title: 'PROFIL TENSIONNEL', label: 'Consignes', body: function () { return C.PROFIL_TEXTE; } },
    { id: 'libre', name: 'Document libre', ico: '📝', title: '', label: 'Texte', body: function () { return ''; } }
  ];
  function medName() { return (cfg.medName || '').trim() || 'le Docteur ………………'; }
  function who(f) { return (f.nom || '').trim() ? (f.nom || '').trim() : '………………………'; }
  function docFields() { return { nom: val('g_nom'), date: val('g_date'), jours: val('g_jours'), debut: val('g_debut') }; }

  function viewDocs() {
    var h = '<div class="muted" style="margin-bottom:10px">Documents prêts à imprimer ou à enregistrer en PDF, sans dossier patient. Choisis un modèle, remplis, puis « Imprimer / PDF ».</div>';
    h += '<div class="docs">' + DOCM.map(function (m, i) { return '<button class="docm" data-docm="' + i + '"><b>' + m.ico + '</b>' + esc(m.name) + '</button>'; }).join('') + '</div>';
    var ok = IMG.hdr || IMG.ftr || cfg.cabNom;
    h += '<div class="card" style="margin-top:12px"><b>Impression</b><div class="muted">Papier : ' + esc(cfg.paper || 'A4') + ' · En-tête : ' + (IMG.hdr ? 'image' : cfg.cabNom ? 'texte' : 'aucun') + ' · Pied de page : ' + (IMG.ftr ? 'image' : 'aucun') + '</div>' +
      '<div style="margin-top:8px"><button class="btn sm" data-go="reglages">Régler l\'en-tête, le pied de page et le papier</button></div></div>';
    return h + '<div style="height:20px"></div>';
  }

  var docState = null;
  function openDocForm(i) {
    var m = DOCM[i]; docState = { m: m, touched: false };
    var names = S.model.Patients.slice().sort(function (a, b) { return C.nomAffiche(a).localeCompare(C.nomAffiche(b), 'fr'); }).map(function (p) { return '<option value="' + esc(fullName(p)) + '">'; }).join('');
    var rp = m.extra === 'repos';
    var h = '<h2>' + esc(m.ico + ' ' + m.name) + '</h2><label class="f">Nom du patient (facultatif)</label><input id="g_nom" list="dl_pat" autocomplete="off" placeholder="Saisir un nom ou en choisir un"><datalist id="dl_pat">' + names + '</datalist>' +
      '<div class="grid2"><div><label class="f">Date</label><input id="g_date" type="date" value="' + today() + '"></div>' + (rp ? '<div><label class="f">Nombre de jours</label><input id="g_jours" inputmode="numeric" value="3"></div>' : '<div></div>') + '</div>' +
      (rp ? '<label class="f">À compter du</label><input id="g_debut" type="date" value="' + today() + '">' : '') +
      '<label class="f">' + esc(m.label) + '</label><textarea id="g_body" style="min-height:34vh" placeholder="' + esc(m.ph || '') + '"></textarea>' +
      '<div class="grid2" style="margin-top:14px"><button class="btn" id="b_cancel">Fermer</button><button class="btn pri" data-act="docprint">Imprimer / PDF</button></div>';
    openSheet(h, {});
    $('#b_cancel').onclick = function () { closeSheet(true); };
    refreshBody();
  }
  function refreshBody() {
    if (!docState || docState.touched) return;
    var f = docFields(), b = $('#g_body'); if (b) b.value = docState.m.body(f);
  }

  // ---- Cachet (meme format que le PC : code XXXXX-XXXXX unique, empreinte SHA-256 du titre + contenu)
  var CACHET_ALPHA = '23456789ABCDEFGHJKMNPQRSTUVWXYZ';
  function cachetLines() { return [cfg.cach1, cfg.cach2, cfg.cach3].map(function (x) { return (x || '').trim(); }).filter(function (x) { return x; }); }
  function newCachetCode() {
    var used = {}; S.model.Documents.forEach(function (d) { if (d.CachetCode) used[d.CachetCode] = 1; });
    for (var k = 0; k < 100; k++) {
      var out = '', buf = new Uint8Array(1);
      while (out.length < 11) { crypto.getRandomValues(buf); if (buf[0] >= 248) continue; if (out.length === 5) out += '-'; out += CACHET_ALPHA[buf[0] % 31]; }
      if (!used[out]) return out;
    }
    throw new Error('Impossible de générer un code unique');
  }
  function cachetHash(titre, contenu) {
    var norm = ((titre || '').trim() + '\n' + (contenu || '').trim()).replace(/\r\n/g, '\n');
    return crypto.subtle.digest('SHA-256', new TextEncoder().encode(norm)).then(function (b) {
      return Array.prototype.map.call(new Uint8Array(b), function (x) { return ('0' + x.toString(16)).slice(-2); }).join('').toUpperCase();
    });
  }
  function cachetFrag(s) { return String(s || '').toUpperCase().replace(/[^0-9A-Z]/g, ''); }
  function stampHtml(code) {
    var ls = cachetLines(), h = '';
    ls.forEach(function (l, i) { h += '<div style="font:' + (i === 0 ? 'bold 11.5pt' : '9.5pt') + ' \'Segoe UI\',Arial,sans-serif;margin-top:' + (i ? '1.5pt' : '0') + '">' + esc(l) + '</div>'; });
    h += '<div style="font:9pt Consolas,\'Courier New\',monospace;letter-spacing:.04em;' + (ls.length ? 'border-top:.5pt solid #1F3A93;margin-top:4pt;padding-top:3pt' : '') + '">' + esc(code) + '</div>';
    return '<div class="stamp" style="display:inline-block;color:#1F3A93;text-align:center;min-width:32mm;max-width:70mm">' +
      '<div style="border:1.3pt solid #1F3A93;padding:2pt"><div style="border:.5pt solid #1F3A93;padding:5pt 9pt">' + h + '</div></div>' +
      '<div style="font:italic 7pt \'Segoe UI\',Arial,sans-serif;margin-top:2pt">(signature électronique unique)</div></div>';
  }
  function printHtml(html) {
    window.__lastDocHtml = html;
    var old = $('#printfrm'); if (old) old.remove();
    var ifr = document.createElement('iframe'); ifr.id = 'printfrm'; ifr.setAttribute('aria-hidden', 'true');
    ifr.style.cssText = 'position:fixed;right:0;bottom:0;width:0;height:0;border:0;opacity:0';
    ifr.onload = function () { setTimeout(function () { try { ifr.contentWindow.focus(); ifr.contentWindow.print(); } catch (e) { toast('Impression impossible sur ce navigateur'); } }, 350); };
    ifr.srcdoc = html; document.body.appendChild(ifr);
  }
  // Recherche d'un code (partielle, 3 caracteres minimum) : documents du telephone (synchronises avec le PC)
  function cachetSearch(q) {
    var f = cachetFrag(q), box = $('#cach_res'); if (!box) return;
    if (f.length < 3) { box.innerHTML = '<div class="muted">Saisis au moins 3 caractères du code.</div>'; return; }
    var hits = S.model.Documents.filter(function (d) { return d.CachetCode && cachetFrag(d.CachetCode).indexOf(f) >= 0; })
      .sort(function (a, b) { return String(b.CachetAt || '') < String(a.CachetAt || '') ? -1 : 1; }).slice(0, 50);
    if (!hits.length) { box.innerHTML = '<div class="muted">Aucun document avec ce code.</div>'; return; }
    box.innerHTML = hits.map(function (d) {
      var who = d.PatientId > 0 ? pname(d.PatientId) : (d.PatientNom || '?');
      return '<div class="card" data-cdoc="' + d.Id + '"><div class="row"><b class="grow" style="font-family:monospace">' + esc(d.CachetCode) + '</b><span class="muted" id="cst_' + d.Id + '"></span></div>' +
        '<div>' + esc(who) + ' · ' + esc(d.Titre || '') + '</div><div class="muted">Document du ' + fmtDate(C.ymd(d.Date)) + (d.CachetAt ? ' · cacheté le ' + fmtDate(C.ymd(d.CachetAt)) : '') + '</div></div>';
    }).join('');
    hits.forEach(function (d) {
      cachetHash(d.Titre, d.Contenu).then(function (hx) {
        var el = $('#cst_' + d.Id); if (!el) return;
        var ok = d.CachetHash && d.CachetHash === hx;
        el.textContent = ok ? '✓ Inchangé' : '⚠ Modifié depuis le cachet'; el.style.color = ok ? '#2e8b57' : '#b8741f';
      });
    });
  }
  function cachetCard() {
    var sample = cachetLines().length ? stampHtml('XXXXX-XXXXX') : '<div class="muted">Remplis au moins le nom.</div>';
    return '<div class="card"><b>Cachet</b><div class="muted">Imprimé à la demande sous les documents, avec un code unique par document. Ces lignes restent sur ce téléphone.</div>' +
      '<label class="f">Ligne 1 (nom)</label><input id="ps_cach1" value="' + esc(cfg.cach1 || '') + '" placeholder="Dr Prénom NOM">' +
      '<label class="f">Ligne 2 (spécialité)</label><input id="ps_cach2" value="' + esc(cfg.cach2 || '') + '">' +
      '<label class="f">Ligne 3 (localisation)</label><input id="ps_cach3" value="' + esc(cfg.cach3 || '') + '">' +
      '<div id="cach_prev" style="margin:10px 0;text-align:center;background:#fff;padding:8px;border-radius:8px">' + sample + '</div>' +
      '<label class="f">Vérifier un code (même partiel)</label><input id="cach_q" placeholder="ex. 7K3P" autocapitalize="characters" autocomplete="off">' +
      '<div id="cach_res" style="margin-top:8px"></div></div>';
  }

  function esch(s) { return esc(s).replace(/\n/g, '<br>'); }
  function docHtml(m, f, body, stamp) {
    var a5 = (cfg.paper || 'A4') === 'A5', W = a5 ? '148mm' : '210mm', Hh = a5 ? '210mm' : '297mm';
    var head = IMG.hdr ? '<div class="hd"><img src="' + IMG.hdr + '"></div>' : (cfg.cabNom || cfg.cabAdr || cfg.cabTel) ? '<div class="hd txt"><b>' + esc(cfg.cabNom || '') + '</b><br>' + esc(cfg.cabAdr || '') + (cfg.cabTel ? '<br>Tél. : ' + esc(cfg.cabTel) : '') + '</div>' : '';
    var foot = IMG.ftr ? '<div class="ft"><img src="' + IMG.ftr + '"></div>' : '';
    var meta = '<div class="meta"><span>' + (f.nom && f.nom.trim() ? 'Patient : <b>' + esc(f.nom.trim()) + '</b>' : '') + '</span><span>' + (cfg.lieu ? esc(cfg.lieu) + ', le ' : 'Le ') + fmtDate(f.date || today()) + '</span></div>';
    var sign = m.id === 'ord' || m.id === 'libre' || m.id === 'bilan' ? '' : '<div class="sig">' + esc(cfg.medName || '') + '</div>';
    return '<!DOCTYPE html><html><head><meta charset="utf-8"><title>' + esc(m.name) + '</title><style>@page{size:' + (a5 ? 'A5' : 'A4') + ';margin:0}html,body{margin:0;padding:0;background:#fff;color:#000}' +
      '.pg{width:' + W + ';min-height:' + Hh + ';position:relative;box-sizing:border-box;font:12pt/1.5 "Times New Roman",Times,serif}.hd img,.ft img{width:100%;display:block}.hd.txt{padding:10mm 16mm 0;text-align:center;font-size:12pt}' +
      '.ft{position:fixed;left:0;right:0;bottom:0;width:' + W + '}.ct{padding:8mm 16mm}.ttl{text-align:center;font-weight:bold;font-size:15pt;letter-spacing:.05em;margin:6mm 0 5mm;text-decoration:underline}' +
      '.meta{display:flex;justify-content:space-between;margin-bottom:8mm;font-size:11.5pt}.bd{white-space:pre-wrap;font-size:' + (m.id === 'ord' ? '13pt' : '12pt') + ';' + (m.id === 'ord' ? 'line-height:1.9' : '') + '}.sig{margin-top:14mm;text-align:right;padding-right:6mm;font-weight:bold}</style></head><body><div class="pg">' + head +
      '<div class="ct">' + (m.title ? '<div class="ttl">' + esc(m.title) + '</div>' : '') + meta + '<div class="bd">' + esc(body) + '</div>' + (stamp ? '<div style="text-align:right;margin-top:10mm;page-break-inside:avoid">' + stamp + '</div>' : sign) + '</div>' + foot + '</div>' +
      '<script>window.onload=function(){var f=document.querySelector(".ft"),c=document.querySelector(".ct");if(f&&c)c.style.paddingBottom=(f.offsetHeight+16)+"px";};<\/script></body></html>';
  }
  function doPrint() {
    if (!docState) return;
    var f = docFields(), body = val('g_body');
    if (!body.trim()) { toast('Le document est vide'); return; }
    printHtml(docHtml(docState.m, f, body));
  }

  // Reglages d'impression (stockes sur le telephone, non synchronises)
  function printCard() {
    function inp(id, lab, ph) { return '<label class="f">' + lab + '</label><input id="ps_' + id + '" value="' + esc(cfg[id] || '') + '" placeholder="' + esc(ph || '') + '">'; }
    function img(w, lab) { return '<label class="f">' + lab + '</label><div class="row"><input type="file" accept="image/*" id="ps_img_' + w + '" class="grow">' + (IMG[w] ? '<button class="btn dng sm" data-act="psdel" data-which="' + w + '">Retirer</button>' : '') + '</div>' + (IMG[w] ? '<img src="' + IMG[w] + '" alt="" style="width:100%;border:1px solid var(--line);border-radius:8px;margin-top:6px">' : ''); }
    return '<div class="card"><b>Impression des documents</b><div class="muted">Utilisés pour les documents générés dans l\'onglet Documents. Ces réglages restent sur ce téléphone.</div>' +
      inp('medName', 'Nom du médecin (certificats)', 'Dr Prénom NOM') + inp('lieu', 'Ville (« Tunis, le … »)', '') + inp('cabNom', 'Cabinet : nom (si pas d\'image d\'en-tête)', '') + inp('cabAdr', 'Cabinet : adresse', '') + inp('cabTel', 'Cabinet : téléphone', '') +
      '<label class="f">Papier</label><select id="ps_paper"><option value="A4"' + ((cfg.paper || 'A4') === 'A4' ? ' selected' : '') + '>A4</option><option value="A5"' + (cfg.paper === 'A5' ? ' selected' : '') + '>A5</option></select>' +
      img('hdr', 'Image d\'en-tête (facultatif)') + img('ftr', 'Image de pied de page (facultatif)') + '</div>';
  }
  function importImage(which, file) {
    if (!file) return;
    var fr = new FileReader();
    fr.onload = function () {
      var im = new Image();
      im.onload = function () {
        var w = Math.min(im.width, 1800), h = Math.round(im.height * w / im.width), cv = document.createElement('canvas'); cv.width = w; cv.height = h;
        var g = cv.getContext('2d'); g.fillStyle = '#fff'; g.fillRect(0, 0, w, h); g.drawImage(im, 0, 0, w, h);
        IMG[which] = cv.toDataURL('image/jpeg', .92); idbSet(which, IMG[which]); toast('Image enregistrée'); render();
      };
      im.onerror = function () { toast('Image illisible'); };
      im.src = fr.result;
    };
    fr.readAsDataURL(file);
  }

  // ---- reglages
  function viewSettings() {
    var m = S.model;
    var st = cfg.lastSync ? 'Dernière synchronisation : ' + new Date(cfg.lastSync).toLocaleString('fr-FR') : 'Jamais synchronisé';
    return '<div class="card"><b>Google Drive</b><div class="muted" style="margin:4px 0 8px">' + esc(st) + (cfg.lastMsg ? '<br>' + esc(cfg.lastMsg) : '') + '</div>' +
      '<label class="f">Identifiant client OAuth (type « Application Web »)</label><input id="clientId" placeholder="xxxxxxxx.apps.googleusercontent.com" value="' + esc(cfg.clientId || '') + '" autocapitalize="off" autocomplete="off" spellcheck="false">' +
      '<div class="grid2" style="margin-top:10px"><button class="btn pri" data-act="sync">Synchroniser</button><button class="btn" data-act="saveclient">Enregistrer l\'identifiant</button></div></div>' +
      printCard() + cachetCard() + '<div class="card"><b>Données sur ce téléphone</b><div class="muted">' + m.Patients.length + ' patients · ' + m.Consultations.length + ' consultations · ' + m.Documents.length + ' documents</div>' +
      '<div style="margin-top:10px"><button class="btn dng" data-act="wipe">Effacer les données de ce téléphone</button></div><div class="muted" style="margin-top:4px">Le PC et Google Drive ne sont pas touchés ; une nouvelle synchronisation recharge tout.</div></div>';
  }

  // ------------------------------------------------------------------ feuilles (formulaires)
  function openSheet(html, opts) {
    closeSheetDom();
    var bk = document.createElement('div'); bk.className = 'bk'; bk.id = 'sheetbk';
    bk.innerHTML = '<div class="sheet" id="sheet">' + html + '</div>';
    document.body.appendChild(bk);
    S.sheet = opts || {};
    history.pushState({ sheet: 1 }, '', location.href);
    bk.addEventListener('mousedown', function (e) { if (e.target === bk) { history.back(); } });
    bk.addEventListener('touchstart', function (e) { if (e.target === bk) { e.preventDefault(); history.back(); } }, { passive: false });
    return $('#sheet');
  }
  function closeSheetDom() { var b = $('#sheetbk'); if (b) b.remove(); }
  function dismissSheet() { var s = S.sheet; S.sheet = null; try { if (s && s.onDismiss && !s.discard) s.onDismiss(); } finally { closeSheetDom(); render(); } }
  function closeSheet(discard) { if (S.sheet) { S.sheet.discard = !!discard; S.sheet.onDismiss = S.sheet.onDismiss; history.back(); } }
  function val(id) { var e = $('#' + id); return e ? e.value : ''; }
  function chk(id) { var e = $('#' + id); return e && e.checked ? 1 : 0; }

  var FLAGS = ['Visite', 'ADistance', 'Controle', 'Creditee', 'ActeEcg', 'ActeEchographie', 'ActeHolter', 'ActeBs', 'ActeCatheter', 'ActeHd'];
  function sameRow(a, b) {
    function norm(o) { var r = {}; Object.keys(o).sort().forEach(function (k) { var v = o[k]; if (FLAGS.indexOf(k) >= 0) v = v ? 1 : 0; else if (v === '') v = null; r[k] = v === undefined ? null : v; }); return JSON.stringify(r); }
    return norm(a) === norm(b);
  }

  function editPatient(p) {
    var isNew = !p; p = p || { Nom: '', Prenom: '', Sexe: null };
    var h = '<h2>' + (isNew ? 'Nouveau patient' : 'Modifier le patient') + '</h2>' +
      '<label class="f">Nom</label><input id="f_nom" value="' + esc(p.Nom) + '" autocapitalize="characters">' +
      '<label class="f">Prénom</label><input id="f_prenom" value="' + esc(p.Prenom) + '" autocapitalize="words">' +
      '<div class="grid2"><div><label class="f">Sexe</label><select id="f_sexe"><option value="">—</option><option value="M"' + (p.Sexe === 'M' ? ' selected' : '') + '>Homme</option><option value="F"' + (p.Sexe === 'F' ? ' selected' : '') + '>Femme</option></select></div>' +
      '<div><label class="f">Téléphone</label><input id="f_tel" type="tel" value="' + esc(p.Telephone || '') + '"></div></div>' +
      '<div class="grid2"><div><label class="f">Date de naissance</label><input id="f_dn" type="date" value="' + esc(C.ymd(p.DateNaissance)) + '"></div>' +
      '<div><label class="f">ou âge (si date inconnue)</label><input id="f_age" type="number" inputmode="numeric" value="' + (p.DateNaissance ? '' : (C.age(p) != null ? C.age(p) : '')) + '"></div></div>' +
      '<div class="grid2"><div><label class="f">Créatinine</label><input id="f_cr" inputmode="decimal" value="' + (p.Creatinine ? esc(String(p.Creatinine).replace('.', ',')) : '') + '"></div>' +
      '<div><label class="f">Unité</label><select id="f_cru"><option value="u">µmol/L</option><option value="mgl">mg/L</option></select></div></div>' +
      '<label class="f">Antécédents</label><textarea id="f_ant">' + esc(p.Antecedents || '') + '</textarea>' +
      '<div class="grid2" style="margin-top:14px"><button class="btn" id="b_cancel">Annuler</button><button class="btn pri" id="b_save">Enregistrer</button></div>' +
      (isNew ? '' : '<div style="margin-top:8px;text-align:center"><button class="btn dng sm" id="b_del">Supprimer ce patient</button></div>');
    openSheet(h, {});
    $('#b_cancel').onclick = function () { closeSheet(true); };
    $('#b_save').onclick = function () {
      var nom = val('f_nom').trim(), prenom = val('f_prenom').trim();
      if (!nom || !prenom) { toast('Nom et prénom obligatoires'); return; }
      p.Nom = nom; p.Prenom = prenom; p.Sexe = val('f_sexe') || null; p.Telephone = val('f_tel').trim() || null; p.Antecedents = val('f_ant').trim() || null;
      var dn = val('f_dn'); p.DateNaissance = dn ? C.dateOnlyIso(dn) : null;
      var ag = num(val('f_age'));
      if (!dn && ag != null) { if (p.AgeSaisi !== Math.round(ag) || !p.AgeSaisiLe) { p.AgeSaisi = Math.round(ag); p.AgeSaisiLe = C.dateOnlyIso(new Date().getFullYear() + '-' + pad(new Date().getMonth() + 1) + '-' + pad(new Date().getDate())); } }
      else if (dn) { p.AgeSaisi = null; p.AgeSaisiLe = null; }
      var cr = num(val('f_cr')); if (cr != null && val('f_cru') === 'mgl') cr = Math.round(cr * 8.84 * 10) / 10;
      p.Creatinine = cr;
      var wasNew = !p.Id;
      C.save(S.model, 'Patients', p); persist();
      closeSheet(true); toast('Enregistré');
      if (wasNew) setTimeout(function () { go('patient', p.Id); }, 50);
    };
    if ($('#b_del')) $('#b_del').onclick = function () {
      var n = S.model.Consultations.filter(function (c) { return c.PatientId === p.Id; }).length;
      if (!confirm('Supprimer ' + fullName(p) + ' et ses ' + n + ' consultation(s) ?')) return;
      C.remove(S.model, 'Patients', p); persist(); S.sheet.discard = true; S.sheet = null; closeSheetDom();
      history.back(); setTimeout(function () { go('patients'); }, 60); toast('Patient supprimé');
    };
  }

  function editCons(c, pid, visite, day) {
    var isNew = !c;
    c = c || { PatientId: pid, Date: day ? day + C.localIso().substring(10) : C.localIso(), Visite: visite ? 1 : 0, ADistance: 0, Notes: null };
    var origText = RTF.toText(c.Notes || '');
    var off = (/([+-]\d{2}:\d{2}|Z)$/.exec(c.Date || '') || [])[1] || C.localIso().slice(-6);
    function act(id, label, on) { return '<label><input type="checkbox" id="' + id + '"' + (on ? ' checked' : '') + '>' + label + '</label>'; }
    var dt = String(c.Date).substring(0, 16);
    var h = '<h2>' + (isNew ? (visite ? 'Nouvelle visite' : 'Nouvelle consultation') : 'Consultation') + '</h2>' +
      '<label class="f">Date et heure</label><input id="c_date" type="datetime-local" value="' + esc(dt) + '">' +
      '<div class="chk"><input type="checkbox" id="c_vis"' + (c.Visite ? ' checked' : '') + '><label for="c_vis">Visite</label></div>' +
      '<div class="chk"><input type="checkbox" id="c_dist"' + (c.ADistance ? ' checked' : '') + '><label for="c_dist">Consultation à distance</label></div>' +
      '<div class="chk"><input type="checkbox" id="c_ctrl"' + (c.Controle ? ' checked' : '') + '><label for="c_ctrl">Contrôle</label></div>' +
      '<div id="visbox" style="display:' + (c.Visite ? 'block' : 'none') + '"><div class="grid2"><div><label class="f">Clinique</label><input id="c_cli" value="' + esc(c.Clinique || '') + '"></div><div><label class="f">Chambre</label><input id="c_cha" value="' + esc(c.Chambre || '') + '"></div></div>' +
      '</div>' +
      '<label class="f">Notes</label><textarea id="c_notes" style="min-height:34vh">' + esc(origText) + '</textarea>' +
      '<label class="f">Actes réalisés</label><div class="acts">' + act('c_ecg', 'ECG', c.ActeEcg) + act('c_echo', 'Échographie', c.ActeEchographie) + act('c_holter', 'Holter', c.ActeHolter) + act('c_bs', 'BS', c.ActeBs) + act('c_cath', 'Cathéter', c.ActeCatheter) + act('c_acthd', 'HD', c.ActeHd) + '</div>' +
      '<div class="grid2"><div><label class="f">Espèces</label><input id="c_esp" inputmode="decimal" value="' + (c.HonorairesEspeces != null ? esc(String(c.HonorairesEspeces).replace('.', ',')) : '') + '"></div><div><label class="f">Remboursement</label><input id="c_remb" inputmode="decimal" value="' + (c.HonorairesRemboursement != null ? esc(String(c.HonorairesRemboursement).replace('.', ',')) : '') + '"></div></div>' +
      '<div class="grid2" style="margin-top:14px"><button class="btn" id="b_cancel">Annuler</button><button class="btn pri" id="b_save">Enregistrer</button></div>' +
      (isNew ? '' : '<div style="margin-top:8px;text-align:center"><button class="btn dng sm" id="b_del">Supprimer cette consultation</button></div>');
    var untouched = null;
    function commit() {
      var txt = val('c_notes'), d = val('c_date');
      if (!d) return false;
      if (isNew && !txt.trim() && !num(val('c_esp')) && !num(val('c_remb')) && !chk('c_ecg') && !chk('c_echo') && !chk('c_holter') && !chk('c_bs') && !chk('c_cath') && !chk('c_acthd') && !chk('c_ctrl') && !(chk('c_vis') && val('c_cli').trim())) return false;
      var n = Object.assign({}, c);
      if (d !== dt) n.Date = d.length === 16 ? d + ':00.0000000' + off : d;
      n.Visite = chk('c_vis'); n.ADistance = chk('c_dist'); n.Controle = chk('c_ctrl');
      if (n.Visite) { n.Clinique = val('c_cli').trim() || null; n.Chambre = val('c_cha').trim() || null; }
      if (txt !== origText) n.Notes = txt.trim() ? RTF.toRtf(txt) : null;
      n.ActeEcg = chk('c_ecg'); n.ActeEchographie = chk('c_echo'); n.ActeHolter = chk('c_holter'); n.ActeBs = chk('c_bs'); n.ActeCatheter = chk('c_cath'); n.ActeHd = chk('c_acthd');
      n.HonorairesEspeces = num(val('c_esp')); n.HonorairesRemboursement = num(val('c_remb'));
      if (!isNew && sameRow(n, c)) return false;
      Object.assign(c, n); C.save(S.model, 'Consultations', c); persist(); return true;
    }
    openSheet(h, { onDismiss: function () { if (commit()) toast('Enregistré'); } });
    $('#c_vis').onchange = function () { $('#visbox').style.display = this.checked ? 'block' : 'none'; };
    $('#b_cancel').onclick = function () { closeSheet(true); };
    $('#b_save').onclick = function () { closeSheet(false); };
    if ($('#b_del')) $('#b_del').onclick = function () {
      if (!confirm('Supprimer cette consultation ?')) return;
      C.remove(S.model, 'Consultations', c); persist(); closeSheet(true); toast('Supprimée');
    };
  }

  function editDoc(d, pid, type) {
    var isNew = !d;
    d = d || { PatientId: pid, Type: type || 0, Titre: type === 2 ? "Compte rendu d'échographie" : C.DOC_TYPES[type || 0], Contenu: type === 5 ? C.PROFIL_TEXTE : '', Date: C.localIso() };
    function defText(t) { return t === 5 ? C.PROFIL_TEXTE : ''; }
    var orig = RTF.toText(d.Contenu || ''), wasRtf = RTF.isRtf(d.Contenu);   // documents en texte simple, comme sur le PC
    var opts = C.DOC_TYPES.map(function (t, i) { return '<option value="' + i + '"' + (d.Type === i ? ' selected' : '') + '>' + esc(t) + '</option>'; }).join('');
    var h = '<h2>' + (isNew ? 'Nouveau document' : 'Document') + (d.CachetCode ? '<span id="d_code" style="float:right;font:600 15px monospace;color:#1F3A93" title="Code du cachet de ce document">' + esc(d.CachetCode) + '</span>' : '') + '</h2><label class="f">Type</label><select id="d_type">' + opts + '</select>' +
      '<label class="f">Titre</label><input id="d_titre" value="' + esc(d.Titre || '') + '"><label class="f">Date</label><input id="d_date" type="date" value="' + esc(C.ymd(d.Date)) + '">' +
      '<label class="f">Contenu</label><textarea id="d_txt" style="min-height:40vh">' + esc(orig) + '</textarea>' +
      '<div class="row" style="margin-top:12px"><div class="chk grow"><input type="checkbox" id="d_stamp"' + (d.CachetCode ? ' checked' : '') + '><label for="d_stamp">Apposer le cachet</label></div><button class="btn" id="b_print">Imprimer / PDF</button></div>' +
      '<div class="grid2" style="margin-top:10px"><button class="btn" id="b_cancel">Annuler</button><button class="btn pri" id="b_save">Enregistrer</button></div>' +
      (isNew ? '' : '<div style="margin-top:8px;text-align:center"><button class="btn dng sm" id="b_del">Supprimer ce document</button></div>');
    var lastType = d.Type;
    function commit() {
      var txt = val('d_txt'), day = val('d_date');
      if (isNew && !txt.trim()) return false;
      var n = Object.assign({}, d);
      n.Type = +val('d_type'); n.Titre = val('d_titre').trim() || C.DOC_TYPES[n.Type];
      if (day && day !== C.ymd(d.Date)) n.Date = day + 'T' + (String(d.Date).substring(11, 19) || '00:00:00') + '.0000000' + C.localIso().slice(-6);
      if (txt !== orig) n.Contenu = wasRtf ? RTF.toRtf(txt) : txt;
      if (!isNew && sameRow(n, d)) return false;
      Object.assign(d, n); C.save(S.model, 'Documents', d); persist(); return true;
    }
    openSheet(h, { onDismiss: function () { if (commit()) toast('Enregistré'); } });
    $('#d_type').onchange = function () {
      var t = C.DOC_TYPES[lastType], nt = +this.value;
      if (!val('d_titre') || val('d_titre') === t) $('#d_titre').value = C.DOC_TYPES[nt];
      var cur = val('d_txt').trim();
      if (!cur || cur === defText(lastType)) $('#d_txt').value = defText(nt);
      lastType = nt;
    };
    $('#b_cancel').onclick = function () { closeSheet(true); };
    $('#b_save').onclick = function () { closeSheet(false); };
    if ($('#b_del')) $('#b_del').onclick = function () { if (!confirm('Supprimer ce document ?')) return; C.remove(S.model, 'Documents', d); persist(); closeSheet(true); toast('Supprimé'); };
    // Impression / PDF : le document est enregistre ; avec le cachet, un code unique lui est attribue (1 document = 1 code)
    $('#b_print').onclick = function () {
      if (!val('d_txt').trim()) { toast('Le document est vide'); return; }
      var stamp = $('#d_stamp').checked;
      if (stamp && !cachetLines().length) { toast('Remplis d\'abord le cachet dans Réglages'); return; }
      if (commit()) { isNew = false; orig = val('d_txt'); }
      var body = RTF.toText(d.Contenu || ''), who = d.PatientId > 0 ? pname(d.PatientId) : (d.PatientNom || '');
      var m = { id: d.Type === 0 ? 'ord' : 'libre', name: d.Titre || 'Document', title: d.Titre || '' }, f = { nom: who, date: C.ymd(d.Date) };
      if (!stamp) { printHtml(docHtml(m, f, body)); return; }
      cachetHash(d.Titre, d.Contenu).then(function (hx) {
        if (!d.CachetCode) d.CachetCode = newCachetCode();
        d.CachetHash = hx; d.CachetAt = C.localIso();
        C.save(S.model, 'Documents', d); persist();
        var hd = $('#d_code');
        if (!hd) { var h2 = $('.sheet h2') || document.querySelector('h2'); if (h2) h2.insertAdjacentHTML('beforeend', '<span id="d_code" style="float:right;font:600 15px monospace;color:#1F3A93">' + esc(d.CachetCode) + '</span>'); }
        printHtml(docHtml(m, f, body, stampHtml(d.CachetCode)));
        toast('Cachet : ' + d.CachetCode);
      }).catch(function (e) { toast('Cachet impossible : ' + e.message); });
    };
  }

  // ------------------------------------------------------------------ evenements
  document.addEventListener('click', function (e) {
    var t = e.target.closest('[data-docm],[data-open],[data-act],[data-tab],[data-cons],[data-doc],[data-honor],[data-go],[data-cons-open],[data-pu],[data-pn],[data-pt],[data-vmode],[data-vsort],[data-vday],[data-bar],[data-htype],[data-hempty],[data-hmore],[data-nvp],[data-cred],[data-hunpaid],[data-hmon],[data-csort],[data-cdoc]');
    if (!t || e.target.closest('a')) return;
    var d = t.dataset;
    if (d.open) return go('patient', +d.open);
    if (d.go) return go(d.go);
    if (d.pu) { var pu = d.pu.split(':'), st = pu[0] === 'v' ? S.vm : S.hm, nu = +pu[1]; if (pu[0] === 'h') { if (nu === 3 && st.unit !== 3) { var rr = rangeOf(st.anchor, st.unit); st.from = rr[0]; st.to = rr[1]; } else if (st.unit === 3 && nu !== 3) st.anchor = st.from; st.shown = 100; st.tip = null; } st.unit = nu; return render(); }
    if (d.pn) { var pn = d.pn.split(':'), sv = pn[0] === 'v' ? S.vm : S.hm, un = (pn[0] === 'v' && S.vm.mode === 2) ? 1 : sv.unit; sv.anchor = shiftA(sv.anchor, un, +pn[1]); if (pn[0] === 'v') sv.sel = sv.mode === 2 ? ymdD(dOf(sv.anchor)) : sv.sel; else { sv.shown = 100; sv.tip = null; } return render(); }
    if (d.pt) { var sx = d.pt === 'v' ? S.vm : S.hm; sx.anchor = today(); if (d.pt === 'v') sx.sel = today(); else { sx.shown = 100; sx.tip = null; } return render(); }
    if (d.vmode) { S.vm.mode = +d.vmode; if (S.vm.mode === 2) S.vm.sel = S.vm.sel || today(); return render(); }
    if (d.vsort) { S.vm.asc = !S.vm.asc; return render(); }
    if (d.vday) { S.vm.sel = d.vday; S.vm.anchor = d.vday; return render(); }
    if (d.bar) { S.hm.tip = S.hm.tip === d.bar ? null : d.bar; return render(); }
    if (d.htype !== undefined) { S.hm.type = +d.htype; S.hm.shown = 100; return render(); }
    if (d.hempty) { S.hm.empty = !S.hm.empty; S.hm.shown = 100; return render(); }
    if (d.hmore) { S.hm.shown += 100; return render(); }
    if (d.hunpaid) { S.hm.unpaid = d.hunpaid === 'on' ? true : !S.hm.unpaid; if (S.hm.unpaid) { S.hm.type = 2; S.hm.empty = false; } S.hm.shown = 100; return render(); }
    if (d.cdoc) { var cd = S.model.Documents.filter(function (x) { return x.Id === +d.cdoc; })[0]; if (cd) editDoc(cd, cd.PatientId); return; }
    if (d.csort) { S.consAsc = !S.consAsc; return render(); }
    if (d.hmon) { S.hm.monday = !S.hm.monday; S.hm.shown = 100; S.hm.tip = null; return render(); }
    if (d.cred) {
      var ids = d.cred.split(',').map(Number), vs = S.model.Consultations.filter(function (x) { return ids.indexOf(x.Id) >= 0; });
      var nv = vs.every(function (x) { return !!x.Creditee; }) ? 0 : 1;
      vs.forEach(function (x) { x.Creditee = nv; C.save(S.model, 'Consultations', x); });
      persist(); toast(nv ? 'Hospitalisation créditée' : 'Hospitalisation non créditée'); return render();
    }
    if (d.nvp) return pickVisitPatient(+d.nvp);
    if (d.docm !== undefined) return openDocForm(+d.docm);
    if (d.tab) { S.tab = d.tab; return render(); }
    if (d.honor) { S.honor = d.honor; return render(); }
    if (d.cons) return editCons(S.model.Consultations.filter(function (c) { return c.Id === +d.cons; })[0]);
    if (d.consOpen) { var c = S.model.Consultations.filter(function (x) { return x.Id === +d.consOpen; })[0]; if (c) { go('patient', c.PatientId); setTimeout(function () { editCons(c); }, 60); } return; }
    if (d.doc) return editDoc(S.model.Documents.filter(function (x) { return x.Id === +d.doc; })[0]);
    var a = d.act, p = pat(S.pid);
    if (a === 'editpat') editPatient(p);
    else if (a === 'newcons') editCons(null, S.pid, false);
    else if (a === 'newvis') editCons(null, S.pid, true);
    else if (a === 'docprint') doPrint();
    else if (a === 'psdel') { var wh = d.which; delete IMG[wh]; idbSet(wh, null); render(); }
    else if (a === 'vnew') newVisitSheet(S.vm.sel);
    else if (a === 'nvnew') { var nb = $('#nv_new'); if (nb) { nb.style.display = nb.style.display === 'none' ? 'block' : 'none'; if (nb.style.display === 'block') { var nn = $('#nv_nom'); if (nn) nn.focus(); } } }
    else if (a === 'nvcreate') createVisitPatient();
    else if (a === 'neword') editDoc(null, S.pid, 0);
    else if (a === 'newdoc') editDoc(null, S.pid, 1);
    else if (a === 'newecho') editDoc(null, S.pid, 2);
    else if (a === 'newprof') editDoc(null, S.pid, 5);
    else if (a === 'newbilan') editDoc(null, S.pid, 4);
    else if (a === 'newhosp') editDoc(null, S.pid, 3);
    else if (a === 'sync') { cfg.clientId = ($('#clientId') || {}).value ? $('#clientId').value.trim() : cfg.clientId; saveCfg(); sync(true); }
    else if (a === 'saveclient') { cfg.clientId = val('clientId').trim(); saveCfg(); toast('Identifiant enregistré'); }
    else if (a === 'wipe') { if (confirm('Effacer toutes les données de ce téléphone ?\nLes modifications non synchronisées seront perdues.')) { S.model = C.newModel(); cfg.lastMerged = null; cfg.dirty = false; cfg.lastFile = null; saveCfg(); persistNow(); render(); toast('Données effacées'); } }
  });
  document.addEventListener('input', function (e) {
    if (e.target.id === 'nv_q') { fillNv(); return; }
    if (e.target.id === 'cach_q') { cachetSearch(e.target.value); return; }
    if (/^ps_cach[123]$/.test(e.target.id)) { cfg[e.target.id.slice(3)] = e.target.value.trim(); saveCfg(); var pv = $('#cach_prev'); if (pv) pv.innerHTML = cachetLines().length ? stampHtml('XXXXX-XXXXX') : '<div class="muted">Remplis au moins le nom.</div>'; return; }
    if (e.target.id === 'g_body' && docState) { docState.touched = true; return; }
    if (/^g_(nom|date|jours|debut)$/.test(e.target.id)) { refreshBody(); return; }
    if (e.target.id === 'hq') { S.hm.q = e.target.value; S.hm.shown = 100; var hp = e.target.selectionStart; render(); var hq = $('#hq'); hq.focus(); try { hq.setSelectionRange(hp, hp); } catch (x) { } return; }
    if (e.target.id === 'q') { S.q = e.target.value; var pos = e.target.selectionStart; render(); var q = $('#q'); q.focus(); try { q.setSelectionRange(pos, pos); } catch (x) { } }
  });
  document.addEventListener('change', function (e) {
    if (/^ps_img_(hdr|ftr)$/.test(e.target.id)) { importImage(e.target.id.slice(7), e.target.files && e.target.files[0]); return; }
    if (/^ps_/.test(e.target.id)) { cfg[e.target.id.slice(3)] = e.target.value.trim(); saveCfg(); if (e.target.id === 'ps_paper') toast('Papier : ' + e.target.value); return; }
    if (e.target.id === 'h_from' || e.target.id === 'h_to') { if (e.target.value) { S.hm[e.target.id === 'h_from' ? 'from' : 'to'] = e.target.value; S.hm.shown = 100; S.hm.tip = null; render(); } return; }
    if (e.target.id === 'sort') { cfg.sort = e.target.value; saveCfg(); render(); } });
  $('#btnBack').onclick = function () { history.back(); };
  $('#btnSync').onclick = function () { sync(true); };

  // ------------------------------------------------------------------ Google Drive
  var SCOPE = 'https://www.googleapis.com/auth/drive.file', API = 'https://www.googleapis.com/drive/v3', UP = 'https://www.googleapis.com/upload/drive/v3';
  var token = null, tokenExp = 0, gisReady = null;
  function loadGis() {
    if (window.google && google.accounts && google.accounts.oauth2) return Promise.resolve();
    if (gisReady) return gisReady;
    gisReady = new Promise(function (res, rej) {
      var s = document.createElement('script'); s.src = 'https://accounts.google.com/gsi/client'; s.onload = res;
      s.onerror = function () { gisReady = null; rej(new Error('Hors ligne : impossible de joindre Google.')); }; document.head.appendChild(s);
    });
    return gisReady;
  }
  function auth(interactive) {
    if (token && Date.now() < tokenExp) return Promise.resolve();
    if (!cfg.clientId) return Promise.reject(new Error('Renseigne d\'abord l\'identifiant client dans Réglages.'));
    return loadGis().then(function () {
      return new Promise(function (res, rej) {
        var cl = google.accounts.oauth2.initTokenClient({
          client_id: cfg.clientId, scope: SCOPE,
          callback: function (r) { if (r.error) rej(new Error('Connexion refusée (' + r.error + ')')); else { token = r.access_token; tokenExp = Date.now() + (r.expires_in - 60) * 1000; cfg.connected = true; saveCfg(); res(); } },
          error_callback: function (er) { rej(new Error(er && er.type === 'popup_closed' ? 'Connexion annulée.' : 'Connexion impossible' + (er && er.type ? ' (' + er.type + ')' : ''))); }
        });
        cl.requestAccessToken({ prompt: interactive ? '' : '' });
      });
    });
  }
  function gfetch(url, opt, retry) {
    opt = opt || {}; opt.headers = Object.assign({ Authorization: 'Bearer ' + token }, opt.headers || {});
    return fetch(url, opt).then(function (r) {
      if (r.status === 401 && !retry) { token = null; return auth(true).then(function () { return gfetch(url, opt, true); }); }
      if (!r.ok) return r.text().then(function (t) { throw new Error('Drive ' + r.status + ' : ' + t.substring(0, 160)); });
      return r;
    });
  }
  function findFolder() {
    if (cfg.folderId) return Promise.resolve(cfg.folderId);
    var q = "name='MedicalApp' and mimeType='application/vnd.google-apps.folder' and trashed=false";
    return gfetch(API + '/files?fields=files(id,name)&q=' + encodeURIComponent(q)).then(function (r) { return r.json(); }).then(function (j) {
      if (!j.files || !j.files.length) throw new Error('Dossier « MedicalApp » introuvable dans Drive. Lance d\'abord la synchronisation sur le PC avec le même projet Google.');
      cfg.folderId = j.files[0].id; saveCfg(); return cfg.folderId;
    });
  }
  function listSnaps(folder) {
    var q = "'" + folder + "' in parents and trashed=false";
    return gfetch(API + '/files?pageSize=1000&fields=files(id,name,size)&q=' + encodeURIComponent(q)).then(function (r) { return r.json(); }).then(function (j) {
      return (j.files || []).filter(function (f) { return C.SNAP_RE.test(f.name); }).map(function (f) { f.key = C.snapshotKey(f.name); return f; }).sort(function (a, b) { return a.key < b.key ? -1 : 1; });
    });
  }
  function download(id) { return gfetch(API + '/files/' + id + '?alt=media').then(function (r) { return r.arrayBuffer(); }).then(function (b) { return new Uint8Array(b); }); }
  function upload(folder, name, bytes) {
    var bd = 'ma' + Math.random().toString(36).slice(2);
    var meta = JSON.stringify({ name: name, parents: [folder] });
    var body = new Blob(['--' + bd + '\r\nContent-Type: application/json; charset=UTF-8\r\n\r\n' + meta + '\r\n--' + bd + '\r\nContent-Type: application/octet-stream\r\n\r\n', bytes, '\r\n--' + bd + '--']);
    return gfetch(UP + '/files?uploadType=multipart&fields=id,name', { method: 'POST', headers: { 'Content-Type': 'multipart/related; boundary=' + bd }, body: body }).then(function (r) { return r.json(); });
  }

  function sync(interactive) {
    if (S.syncing) return Promise.resolve();
    if (!navigator.onLine) { toast('Hors ligne'); return Promise.resolve(); }
    S.syncing = true; render();
    var summary = '';
    return persistNow().then(function () { return auth(interactive); }).then(findFolder).then(function (folder) {
      return listSnaps(folder).then(function (snaps) {
        var cand = snaps.filter(function (s) { return !cfg.lastMerged || s.key > cfg.lastMerged; }).slice(-3);
        var chain = Promise.resolve(), tot = { a: 0, u: 0, d: 0 }, legacy = 0;
        cand.forEach(function (s) {
          chain = chain.then(function () { return download(s.id); }).then(function (bytes) {
            var rm; try { rm = C.fromBytes(bytes); } catch (e) { throw new Error('Fichier ' + s.name + ' illisible : ' + e.message); }
            if (rm.Meta.LastWriter !== cfg.phoneId) {
              if (rm.Patients.length && !rm.Patients[0].Uid) legacy++;
              else { var rep = C.mergeInto(S.model, rm); tot.a += rep.pa + rep.ca + rep.da; tot.u += rep.pu + rep.cu + rep.du; tot.d += rep.pd + rep.cd + rep.dd; }
            }
            cfg.lastMerged = s.key; saveCfg();
          });
        });
        return chain.then(function () {
          summary = tot.a + tot.u + tot.d ? 'Reçu du PC : ' + tot.a + ' ajout(s), ' + tot.u + ' modification(s), ' + tot.d + ' suppression(s).' : 'Rien de nouveau venant du PC.';
          if (legacy) summary += ' ' + legacy + ' ancienne sauvegarde ignorée.';
          var empty = !S.model.Patients.length && !S.model.Deleted.length;
          if (!cfg.dirty || empty) return null;
          var name = C.snapshotName(new Date());
          var bytes = C.toBytes(S.model, { LastWriter: cfg.phoneId, LastWriterName: 'Téléphone' });
          return upload(folder, name, bytes).then(function (f) {
            var prev = cfg.lastFile; cfg.lastFile = f.id; cfg.dirty = false; cfg.lastMerged = C.snapshotKey(name) > (cfg.lastMerged || '') ? C.snapshotKey(name) : cfg.lastMerged; saveCfg();
            summary += ' Envoyé vers le PC.';
            if (prev) return gfetch(API + '/files/' + prev, { method: 'DELETE' }).catch(function () { });
          });
        });
      });
    }).then(function () {
      cfg.lastSync = Date.now(); cfg.lastMsg = summary; saveCfg(); toast(summary || 'Synchronisé');
    }).catch(function (e) {
      cfg.lastMsg = 'Erreur : ' + e.message; saveCfg(); toast(e.message.substring(0, 120));
    }).then(function () { S.syncing = false; return persistNow(); }).then(function () { if (!S.sheet) render(); });
  }

  // ------------------------------------------------------------------ demarrage
  idbGet('hdr').then(function (v) { if (v) IMG.hdr = v; }, function () { });
  idbGet('ftr').then(function (v) { if (v) IMG.ftr = v; }, function () { });
  var started = false;
  function start(raw) {
    if (started) return; started = true;
    if (raw) { try { var m = JSON.parse(raw); m.extra = m.extra || { Patients: [], Consultations: [], Documents: [] }; m.seq = m.seq || { Patients: 0, Consultations: 0, Documents: 0 }; S.model = m; } catch (e) { } }
    C.ensureCols(S.model);
    route(); render();
    if (cfg.connected && cfg.clientId && navigator.onLine) sync(false);
  }
  // Si IndexedDB est indisponible (page ouverte en file:// ou content://) ou bloquee, on demarre quand meme (sans sauvegarde locale).
  try { idbGet('model').then(start, function () { start(null); }); } catch (e) { start(null); }
  setTimeout(function () { start(null); }, 2500);
  window.addEventListener('online', function () { if (cfg.connected && cfg.dirty) sync(false); });
  if ('serviceWorker' in navigator && location.protocol.indexOf('http') === 0) navigator.serviceWorker.register('sw.js').catch(function () { });
  window.__S = S;
})();
