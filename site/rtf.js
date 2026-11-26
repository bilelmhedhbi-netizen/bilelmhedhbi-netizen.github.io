/* Conversion RTF <-> texte brut (suffisant pour les notes et documents de MedicalApp). */
(function (root, factory) {
  if (typeof module === 'object' && module.exports) module.exports = factory();
  else root.RtfLite = factory();
})(typeof self !== 'undefined' ? self : this, function () {
  'use strict';
  var CP1252 = { 0x80: 0x20AC, 0x82: 0x201A, 0x83: 0x0192, 0x84: 0x201E, 0x85: 0x2026, 0x86: 0x2020, 0x87: 0x2021, 0x88: 0x02C6, 0x89: 0x2030, 0x8A: 0x0160, 0x8B: 0x2039, 0x8C: 0x0152, 0x8E: 0x017D, 0x91: 0x2018, 0x92: 0x2019, 0x93: 0x201C, 0x94: 0x201D, 0x95: 0x2022, 0x96: 0x2013, 0x97: 0x2014, 0x98: 0x02DC, 0x99: 0x2122, 0x9A: 0x0161, 0x9B: 0x203A, 0x9C: 0x0153, 0x9E: 0x017E, 0x9F: 0x0178 };
  var SKIP = { fonttbl: 1, colortbl: 1, stylesheet: 1, info: 1, pict: 1, header: 1, footer: 1, generator: 1, listtable: 1, listoverridetable: 1, rsidtbl: 1, themedata: 1, datastore: 1, latentstyles: 1, object: 1, fldinst: 1 };

  function isRtf(s) { return typeof s === 'string' && /^\s*\{\\rtf/.test(s); }

  function toText(rtf) {
    if (!isRtf(rtf)) return rtf == null ? '' : String(rtf);
    var out = '', i = 0, n = rtf.length;
    var stack = [], skip = 0, uc = 1, ucSkip = 0;
    while (i < n) {
      var c = rtf[i];
      if (c === '{') { stack.push({ skip: skip, uc: uc }); i++; continue; }
      if (c === '}') { var s = stack.pop(); if (s) { skip = s.skip; uc = s.uc; } i++; continue; }
      if (c === '\r' || c === '\n') { i++; continue; }
      if (c === '\\') {
        i++;
        var d = rtf[i];
        if (d === '\\' || d === '{' || d === '}') { if (!skip && !ucSkip) out += d; else if (ucSkip) ucSkip--; i++; continue; }
        if (d === "'") {
          var code = parseInt(rtf.substr(i + 1, 2), 16); i += 3;
          if (ucSkip) { ucSkip--; continue; }
          if (!skip) out += String.fromCharCode(CP1252[code] || code);
          continue;
        }
        if (d === '*') { skip++; i++; continue; }
        if (d === '~') { if (!skip) out += ' '; i++; continue; }
        if (d === '-' || d === '_' || d === '|' || d === ':') { i++; continue; }
        var m = /^([a-zA-Z]+)(-?\d+)? ?/.exec(rtf.substr(i, 40));
        if (!m) { i++; continue; }
        i += m[0].length;
        var w = m[1], p = m[2] !== undefined ? parseInt(m[2], 10) : null;
        if (SKIP[w]) { skip++; continue; }
        if (w === 'uc') { if (p !== null) uc = p; continue; }
        if (w === 'u') {
          if (p === null) continue;
          if (p < 0) p += 65536;
          if (!skip) out += String.fromCharCode(p);
          ucSkip = uc; continue;
        }
        if (skip) continue;
        if (w === 'par' || w === 'line' || w === 'sect' || w === 'page') out += '\n';
        else if (w === 'tab') out += '\t';
        else if (w === 'emdash') out += '\u2014';
        else if (w === 'endash') out += '\u2013';
        else if (w === 'bullet') out += '\u2022';
        else if (w === 'lquote') out += '\u2018';
        else if (w === 'rquote') out += '\u2019';
        else if (w === 'ldblquote') out += '\u201C';
        else if (w === 'rdblquote') out += '\u201D';
        continue;
      }
      if (ucSkip) { ucSkip--; i++; continue; }
      if (!skip) out += c;
      i++;
    }
    return out.replace(/[ \t]+\n/g, '\n').replace(/\n+$/, '');
  }

  function toRtf(text) {
    var lines = String(text == null ? '' : text).replace(/\r\n?/g, '\n').split('\n');
    var body = lines.map(function (l) {
      var o = '';
      for (var i = 0; i < l.length; i++) {
        var ch = l[i], code = l.charCodeAt(i);
        if (ch === '\\' || ch === '{' || ch === '}') o += '\\' + ch;
        else if (ch === '\t') o += '\\tab ';
        else if (code > 126) o += '\\u' + (code > 32767 ? code - 65536 : code) + '?';
        else o += ch;
      }
      return o;
    }).join('\\par\r\n');
    return '{\\rtf1\\ansi\\ansicpg1252\\uc1\\deff0{\\fonttbl{\\f0\\fnil Segoe UI;}}\\pard\\plain\\f0\\fs22 ' + body + '}';
  }

  return { isRtf: isRtf, toText: toText, toRtf: toRtf };
});
