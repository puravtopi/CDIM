/* ============================================================
   Output & Mapping editor  (wwwroot/js/output-mapping.js)
   Branches -> conditions -> output -> conversion steps, with a
   live sample-row preview. Loaded on demand by
   Views/OutputMapping/Index.cshtml and mounted on the panel
   rendered by Views/OutputMapping/_MappingEditor.cshtml.
   Saved as JSON into PackageOutputColumns.ConversionConfig.
   ============================================================ */
(function () {
    'use strict';
    if (window.OcMap) return;

    var CFG_OPS = ['equals', 'does not equal', 'is empty', 'is not empty', 'is one of', 'is not one of',
        'does not match pattern', 'is before', 'is after', 'is after today', 'is greater than', 'is less than',
        'is not a valid date', 'is longer than', 'is not N digits (dashes ignored)', 'is not a number ($ and , ignored)'];
    var NO_RHS = ['is empty', 'is not empty', 'is after today', 'is not a valid date', 'is not a number ($ and , ignored)'];
    var OUT_KINDS = [['column', 'Column'], ['value', 'Fixed value'], ['lookup', 'Lookup table'], ['blank', 'Blank']];

    const q2 = v => String(v == null ? '' : v);
const STEP_DEFS = [
  // Text clean-up
  {t: 'trim', g: 'Text clean-up', n: 'Trim spaces', d: {side: 'both', inner: false},
   f: [['side', 'Remove spaces from', 'sel', [['both', 'Both ends'], ['leading', 'Start only'], ['trailing', 'End only']]], ['inner', 'Also collapse repeated spaces inside the value', 'chk']],
   l: o => o.side === 'both' ? (o.inner ? 'Trim + collapse inner spaces' : 'Trim') : 'Trim ' + o.side + ' spaces' + (o.inner ? ' + collapse inner' : ''),
   p: x => { let m; if (x === 'Trim') return {side: 'both', inner: false}; if (x === 'Trim + collapse inner spaces') return {side: 'both', inner: true};
             if ((m = x.match(/^Trim (leading|trailing) spaces( \+ collapse inner)?$/))) return {side: m[1], inner: !!m[2]}; return null; }},
  {t: 'collapse', g: 'Text clean-up', n: 'Collapse repeated spaces', d: {}, f: [], l: () => 'Collapse spaces', p: x => x === 'Collapse spaces' ? {} : null,
   h: 'Turns "100  Main   St" into "100 Main St".'},
  {t: 'accents', g: 'Text clean-up', n: 'Remove accents', d: {}, f: [], l: () => 'Remove accents', p: x => x === 'Remove accents' ? {} : null,
   h: 'é becomes e, ñ becomes n. Some carriers reject accented characters.'},
  {t: 'nonprint', g: 'Text clean-up', n: 'Remove non-printing characters', d: {}, f: [], l: () => 'Remove non-printing characters', p: x => x === 'Remove non-printing characters' ? {} : null,
   h: 'Strips tabs, line breaks and invisible characters that come out of Excel and HR exports.'},
  {t: 'remove', g: 'Text clean-up', n: 'Remove characters', d: {chars: '-'}, f: [['chars', 'Characters to remove', 'text']],
   l: o => 'Remove "' + o.chars + '"', p: x => { const m = x.match(/^Remove "(.*)"$/); return m ? {chars: m[1]} : null; },
   h: 'Each character listed is removed wherever it appears: "() -" turns (202) 555-0147 into 2025550147.',
   pre: [['-', 'Dashes'], ['() -', 'Phone punctuation'], ['$,', 'Currency'], [' ', 'All spaces']]},
  {t: 'keep', g: 'Text clean-up', n: 'Keep only…', d: {what: 'digits'}, f: [['what', 'Keep only', 'sel', [['digits', 'Digits'], ['letters', 'Letters'], ['letters and digits', 'Letters and digits']]]],
   l: o => 'Keep only ' + o.what, p: x => { const m = x.match(/^Keep only (digits|letters|letters and digits)$/); return m ? {what: m[1]} : null; },
   h: 'Everything else is dropped: "(614) 555-0100" with Digits becomes 6145550100.'},
  {t: 'case', g: 'Text clean-up', n: 'Change case', d: {mode: 'Uppercase'}, f: [['mode', 'Make it', 'sel', [['Uppercase', 'UPPERCASE'], ['Lowercase', 'lowercase'], ['Proper case', 'Proper Case']]]],
   l: o => o.mode, p: x => ['Uppercase', 'Lowercase', 'Proper case'].includes(x) ? {mode: x} : null,
   h: 'Proper case handles Mc, Mac and O\' names: "o\'brien" becomes O\'Brien.'},
  {t: 'replace', g: 'Text clean-up', n: 'Replace value', d: {from: 'Y', to: 'Yes'}, f: [['from', 'When the value is', 'text'], ['to', 'change it to', 'text']],
   l: o => 'Replace "' + o.from + '" with "' + o.to + '"', p: x => { const m = x.match(/^Replace "(.*)" with "(.*)"$/); return m ? {from: m[1], to: m[2]} : null; }},
  {t: 'replacelist', g: 'Text clean-up', n: 'Replace using a list', d: {pairs: 'Bi-weekly=BW; Hourly=HR'}, f: [['pairs', 'Pairs (value=new value; …)', 'text']],
   l: o => 'Replace list: ' + o.pairs, p: x => { const m = x.match(/^Replace list: (.*)$/); return m ? {pairs: m[1]} : null; },
   h: 'Several replacements in one step, without creating a lookup table. Values not listed pass through unchanged.'},

  // Formatting
  {t: 'pattern', g: 'Formatting', n: 'Format digits as a pattern', d: {pat: '999-999-9999'}, f: [['pat', 'Pattern (9 = a digit)', 'text']],
   l: o => 'Format as ' + o.pat, p: x => { const m = x.match(/^Format as (.+)$/); return m ? {pat: m[1]} : null; },
   h: 'Digits are poured into the pattern: 6145550100 becomes 614-555-0100. If the digit count doesn\'t fit the pattern, the row fails instead of guessing.',
   pre: [['999-999-9999', 'Phone'], ['(999) 999-9999', 'Phone (brackets)'], ['999-99-9999', 'SSN'], ['99999-9999', 'ZIP+4']]},
  {t: 'affix', g: 'Formatting', n: 'Add prefix or suffix', d: {pos: 'prefix', txt: 'CHK-'}, f: [['pos', 'Add a', 'sel', [['prefix', 'Prefix'], ['suffix', 'Suffix']]], ['txt', 'Text', 'text']],
   l: o => 'Add ' + o.pos + ' "' + o.txt + '"', p: x => { const m = x.match(/^Add (prefix|suffix) "(.*)"$/); return m ? {pos: m[1], txt: m[2]} : null; }},
  {t: 'pad', g: 'Formatting', n: 'Pad left', d: {ch: '0', len: '5'}, f: [['ch', 'Pad with', 'text'], ['len', 'to length', 'num']],
   l: o => 'Pad left with "' + o.ch + '" to ' + o.len, p: x => { const m = x.match(/^Pad left with "(.)" to (\d+)$/); return m ? {ch: m[1], len: m[2]} : null; },
   h: 'Only adds characters. A value already longer than this length is left as is, never cut.'},
  {t: 'padright', g: 'Formatting', n: 'Pad right', d: {ch: ' ', len: '10'}, f: [['ch', 'Pad with', 'text'], ['len', 'to length', 'num']],
   l: o => 'Pad right with "' + o.ch + '" to ' + o.len, p: x => { const m = x.match(/^Pad right with "(.)" to (\d+)$/); return m ? {ch: m[1], len: m[2]} : null; },
   h: 'For fixed-width output. Only adds characters, never cuts.'},
  {t: 'numfmt', g: 'Formatting', n: 'Number format', d: {dp: '2', sep: 'no'}, f: [['dp', 'Decimal places', 'num'], ['sep', 'Thousands separator', 'sel', [['no', 'None (31200.00)'], ['yes', 'Comma (31,200.00)']]]],
   l: o => 'Number format (' + o.dp + ' dp, ' + (o.sep === 'yes' ? 'commas' : 'no commas') + ')',
   p: x => { const m = x.match(/^Number format \((\d+) dp, (commas|no commas)\)$/); return m ? {dp: m[1], sep: m[2] === 'commas' ? 'yes' : 'no'} : null; }},

  // Numbers and money
  {t: 'decimal', g: 'Numbers and money', n: 'To decimal', d: {places: '2'}, f: [['places', 'Decimal places', 'num']],
   l: o => 'To decimal (' + o.places + ')', p: x => { const m = x.match(/^To decimal \((\d+)\)$/); return m ? {places: m[1]} : null; }},
  {t: 'round', g: 'Numbers and money', n: 'Round', d: {dp: '2', how: 'nearest'}, f: [['dp', 'Decimal places', 'num'], ['how', 'Direction', 'sel', [['nearest', 'Nearest'], ['up', 'Up'], ['down', 'Down']]]],
   l: o => 'Round to ' + o.dp + ' dp (' + o.how + ')', p: x => { const m = x.match(/^Round to (\d+) dp \((nearest|up|down)\)$/); return m ? {dp: m[1], how: m[2]} : null; },
   h: 'Use when the rounding direction matters, for example premiums that must round down.'},
  {t: 'multiply', g: 'Numbers and money', n: 'Multiply by', d: {n: '2080'}, f: [['n', 'Multiply the number by', 'num']],
   l: o => 'Multiply by ' + o.n, p: x => { const m = x.match(/^Multiply by ([\d.]+)$/); return m ? {n: m[1]} : null; },
   h: '2080 turns an hourly rate into an annual salary (40 hours × 52 weeks); 26 turns a bi-weekly amount into annual.'},
  {t: 'divide', g: 'Numbers and money', n: 'Divide by', d: {n: '26'}, f: [['n', 'Divide the number by', 'num']],
   l: o => 'Divide by ' + o.n, p: x => { const m = x.match(/^Divide by ([\d.]+)$/); return m ? {n: m[1]} : null; },
   h: 'For example annual ÷ 26 gives a bi-weekly amount.'},
  {t: 'add', g: 'Numbers and money', n: 'Add or subtract', d: {n: '0'}, f: [['n', 'Add (use a minus sign to subtract)', 'num']],
   l: o => 'Add ' + o.n, p: x => { const m = x.match(/^Add (-?[\d.]+)$/); return m ? {n: m[1]} : null; }},
  {t: 'abs', g: 'Numbers and money', n: 'Absolute value', d: {}, f: [], l: () => 'Absolute value', p: x => x === 'Absolute value' ? {} : null,
   h: '-125.00 becomes 125.00.'},
  {t: 'negate', g: 'Numbers and money', n: 'Flip sign', d: {}, f: [], l: () => 'Flip sign', p: x => x === 'Flip sign' ? {} : null,
   h: 'For deduction files that send refunds as positives, or the other way round.'},
  {t: 'mulcol', g: 'Numbers and money', n: 'Multiply by another column', d: {col: 'Salary'}, f: [['col', 'Multiply by', 'col']],
   l: o => 'Multiply by {src.' + o.col + '}', p: x => { const m = x.match(/^Multiply by \{src\.(\w+)\}$/); return m ? {col: m[1]} : null; },
   h: 'For example hourly rate × a Standard Hours column, for clients that don\'t work on 2080 hours.'},

  // Dates
  {t: 'date', g: 'Dates', n: 'Change date format', d: {from: 'Excel date', to: 'MM/DD/YYYY'},
   f: [['from', 'From', 'sel', [['Excel date', 'Excel date'], ['MM/DD/YYYY', 'MM/DD/YYYY'], ['M/D/YYYY', 'M/D/YYYY'], ['YYYY-MM-DD', 'YYYY-MM-DD'], ['YYYYMMDD', 'YYYYMMDD']]],
       ['to', 'To', 'sel', [['MM/DD/YYYY', 'MM/DD/YYYY'], ['YYYY-MM-DD', 'YYYY-MM-DD'], ['YYYYMMDD', 'YYYYMMDD']]]],
   l: o => 'Date to ' + o.to + (o.from !== 'MM/DD/YYYY' ? ' from ' + o.from : ''),
   p: x => { const m = x.match(/^Date to (.+?)( from (.+))?$/); return m ? {to: m[1], from: m[3] || 'MM/DD/YYYY'} : null; }},
  {t: 'adddate', g: 'Dates', n: 'Add or subtract time', d: {n: '30', unit: 'days'}, f: [['n', 'Add (minus to subtract)', 'num'], ['unit', 'Unit', 'sel', [['days', 'Days'], ['months', 'Months'], ['years', 'Years']]]],
   l: o => 'Add ' + o.n + ' ' + o.unit, p: x => { const m = x.match(/^Add (-?\d+) (days|months|years)$/); return m ? {n: m[1], unit: m[2]} : null; },
   h: 'For example coverage that starts 30 days after hire.'},
  {t: 'monthedge', g: 'Dates', n: 'First or last day of the month', d: {which: 'First day of the next month'},
   f: [['which', 'Move to', 'sel', [['First day of the month', 'First day of the month'], ['Last day of the month', 'Last day of the month'], ['First day of the next month', 'First day of the next month']]]],
   l: o => o.which, p: x => ['First day of the month', 'Last day of the month', 'First day of the next month'].includes(x) ? {which: x} : null,
   h: 'Benefit effective dates are almost always the 1st or the last of a month.'},
  {t: 'age', g: 'Dates', n: 'Age as of a date', d: {asof: '01/01/2027'}, f: [['asof', 'Age on (MM/DD/YYYY)', 'text']],
   l: o => 'Age on ' + o.asof, p: x => { const m = x.match(/^Age on (.+)$/); return m ? {asof: m[1]} : null; },
   h: 'Turns DOB into whole years, for age-banded rates. Use the plan year start date.'},
  {t: 'service', g: 'Dates', n: 'Years of service', d: {asof: '01/01/2027'}, f: [['asof', 'Years of service on (MM/DD/YYYY)', 'text']],
   l: o => 'Years of service on ' + o.asof, p: x => { const m = x.match(/^Years of service on (.+)$/); return m ? {asof: m[1]} : null; },
   h: 'From Hire or Rehire Date, for service-based eligibility.'},

  // Combine and split
  {t: 'combine', g: 'Combine and split', n: 'Combine with another column', d: {col: 'FirstName', sep: ', '}, f: [['col', 'Combine with', 'col'], ['sep', 'Separator', 'text']],
   l: o => 'Combine with {src.' + o.col + '} using "' + o.sep + '"', p: x => { const m = x.match(/^Combine with \{src\.(\w+)\} using "(.*)"$/); return m ? {col: m[1], sep: m[2]} : null; },
   h: 'Last Name + ", " + First Name gives SAMPLE, ALEX. Empty values are skipped along with their separator.'},
  {t: 'split', g: 'Combine and split', n: 'Split and keep one part', d: {sep: ',', part: '1'}, f: [['sep', 'Split on', 'text'], ['part', 'Keep part number', 'num']],
   l: o => 'Split on "' + o.sep + '", keep part ' + o.part, p: x => { const m = x.match(/^Split on "(.*)", keep part (\d+)$/); return m ? {sep: m[1], part: m[2]} : null; },
   h: 'Use one output column per part, so nothing is lost: "Sample, Alex" gives Sample (part 1) and Alex (part 2). If the part doesn\'t exist, the row fails.'},
  {t: 'part', g: 'Combine and split', n: 'Take part by position', d: {start: '5', len: '2'}, f: [['start', 'Starting at character', 'num'], ['len', 'Number of characters', 'num']],
   l: o => 'Take ' + o.len + ' characters from position ' + o.start, p: x => { const m = x.match(/^Take (\d+) characters from position (\d+)$/); return m ? {len: m[1], start: m[2]} : null; },
   h: 'Copies a piece into this output column; the source column is untouched. Example: "FL" from Job Code 0618FL. If the value is too short, the row fails rather than returning a partial value.'},

  // Lookups and codes
  {t: 'lookup', g: 'Lookups and codes', n: 'Translate with a lookup table', d: {tbl: 'US States'}, f: [['tbl', 'Lookup table', 'lkp']],
   l: o => 'Lookup in ' + o.tbl, p: x => { const m = x.match(/^Lookup in (.+)$/); return m ? {tbl: m[1]} : null; },
   h: 'A quick translation inside a step. Use a branch with Output = Lookup table when a value not found should go to another branch.'},

  // Empty values and guards
  {t: 'default', g: 'Empty values and guards', n: 'Default if empty', d: {val: '0'}, f: [['val', 'Value to use when empty', 'text']],
   l: o => 'Default "' + o.val + '" if empty', p: x => { const m = x.match(/^Default "(.*)" if empty$/); return m ? {val: m[1]} : null; }},
  {t: 'coalesce', g: 'Empty values and guards', n: 'Use another column if empty', d: {col: 'HireDate'}, f: [['col', 'If empty, use', 'col']],
   l: o => 'If empty use {src.' + o.col + '}', p: x => { const m = x.match(/^If empty use \{src\.(\w+)\}$/); return m ? {col: m[1]} : null; },
   h: 'For example use Hire Date when Rehire Date is blank.'},
  {t: 'failif', g: 'Empty values and guards', n: 'Fail the row if…', d: {when: 'empty', sev: 'Critical'}, f: [['when', 'Fail when the value is', 'sel', [['empty', 'Empty'], ['not a number', 'Not a number'], ['not a valid date', 'Not a valid date']]], ['sev', 'As', 'sel', [['Critical', 'Critical'], ['Warning', 'Warning']]]],
   l: o => 'Fail row (' + o.sev + ') if ' + o.when, p: x => { const m = x.match(/^Fail row \((Critical|Warning)\) if (.+)$/); return m ? {sev: m[1], when: m[2]} : null; },
   h: 'A check after the earlier steps, so a conversion can\'t quietly pass bad data through. It appears in reports like any rule.'}
];


    // Lookup tables are not part of this screen yet, so that step is not offered.
    var STEP_LIST = STEP_DEFS.filter(function (d) { return d.t !== 'lookup'; });
    var STEP_BY = {};
    STEP_LIST.forEach(function (d) { STEP_BY[d.t] = d; });

    var st = null;     // current editor state
    var root = null;   // #oc-map-panel

    /* ---------- small helpers ---------- */
    function esc(s) {
        return String(s == null ? '' : s).replace(/&/g, '&amp;').replace(/</g, '&lt;')
            .replace(/>/g, '&gt;').replace(/"/g, '&quot;');
    }
    function $(sel) { return root.querySelector(sel); }
    function colLabel(c) { return '{src.' + c + '}'; }
    function stripVar(s) {
        var m = String(s || '').match(/^\{src\.(.+)\}$/);
        return m ? m[1] : String(s || '');
    }
    function colOpts(sel) {
        var list = st.cols.map(function (c) { return c.name; });
        if (sel && list.indexOf(sel) < 0) list.unshift(sel);
        if (!list.length) return '<option value="">(no source columns)</option>';
        return list.map(function (c) {
            return '<option value="' + esc(c) + '"' + (c === sel ? ' selected' : '') + '>' + esc(colLabel(c)) + '</option>';
        }).join('');
    }
    function listOpts(list, sel) {
        return list.map(function (o) { return '<option' + (o === sel ? ' selected' : '') + '>' + esc(o) + '</option>'; }).join('');
    }
    function target(b) { return b === 'else' ? st.cfg.else : st.cfg.branches[+b]; }

    /* ---------- config <-> state ---------- */
    function blankOut() {
        var src = stripVar(st.srcField);
        return src ? { kind: 'column', value: src } : { kind: 'blank', value: '' };
    }
    function normOut(o, fallback) {
        if (!o || typeof o !== 'object' || ['column', 'value', 'lookup', 'blank'].indexOf(o.kind) < 0) return fallback;
        var r = { kind: o.kind, value: o.value == null ? '' : String(o.value) };
        if (o.kind === 'lookup') r.on = o.on == null ? '' : String(o.on);
        return r;
    }
    function normSteps(a) {
        return Array.isArray(a) ? a.filter(function (x) { return typeof x === 'string'; }) : [];
    }
    function parseConfig(text) {
        var raw = null;
        try { raw = JSON.parse(text || '{}'); } catch (e) { raw = null; }
        var cfg = { branches: [], else: { out: blankOut(), steps: [] } };
        if (!raw || typeof raw !== 'object') raw = {};
        if (Array.isArray(raw.branches)) {
            cfg.branches = raw.branches.map(function (b) {
                return {
                    match: b && b.match === 'ANY' ? 'ANY' : 'ALL',
                    when: Array.isArray(b && b.when) ? b.when.map(function (w) {
                        return {
                            field: String(w.field || ''), op: CFG_OPS.indexOf(w.op) >= 0 ? w.op : 'equals',
                            kind: w.kind === 'column' ? 'column' : 'value', value: w.value == null ? '' : String(w.value)
                        };
                    }) : [],
                    out: normOut(b && b.out, { kind: 'value', value: '' }),
                    steps: normSteps(b && b.steps)
                };
            });
        }
        if (raw.else) cfg.else = { out: normOut(raw.else.out, blankOut()), steps: normSteps(raw.else.steps) };
        // Every column has Branch 1 plus a separate Else. A mapping with no branch yet (new column, or one saved
        // before Branch 1 existed) starts with Branch 1 holding the output and steps, and a blank Else.
        if (!cfg.branches.length) {
            cfg.branches = [{ match: 'ALL', when: [], out: cfg.else.out, steps: cfg.else.steps }];
            cfg.else = { out: { kind: 'blank', value: '' }, steps: [] };
        }
        return cfg;
    }
    function toJson() {
        function out(o) {
            var r = { kind: o.kind, value: o.kind === 'blank' ? '' : o.value };
            if (o.kind === 'lookup') r.on = o.on || '';
            return r;
        }
        return JSON.stringify({
            version: 2,
            branches: st.cfg.branches.map(function (b) {
                return {
                    match: b.match,
                    when: b.when.map(function (w) { return { field: w.field, op: w.op, kind: w.kind, value: w.value }; }),
                    out: out(b.out), steps: b.steps
                };
            }),
            else: { out: out(st.cfg.else.out), steps: st.cfg.else.steps }
        });
    }

    /* ---------- rendering ---------- */
    function condRow(b, ci, w) {
        var none = NO_RHS.indexOf(w.op) >= 0;
        var kind = none ? '' : w.kind;
        var rhs = kind === 'column'
            ? '<select data-b="' + b + '" data-c="' + ci + '" data-f="value">' + colOpts(w.value) + '</select>'
            : '<input data-b="' + b + '" data-c="' + ci + '" data-f="value" value="' + esc(w.value) + '" placeholder="Value"' + (none ? ' disabled' : '') + '>';
        return '<div class="mp-cond-row">' +
            '<select data-b="' + b + '" data-c="' + ci + '" data-f="field">' + colOpts(w.field) + '</select>' +
            '<select data-b="' + b + '" data-c="' + ci + '" data-f="op">' + listOpts(CFG_OPS, w.op) + '</select>' +
            '<select data-b="' + b + '" data-c="' + ci + '" data-f="kind"' + (none ? ' disabled' : '') + '>' +
            listOpts(['Value', 'Column'], kind === 'column' ? 'Column' : 'Value') + '</select>' +
            rhs +
            '<button type="button" class="btn btn-ghost btn-sm mp-icon-del" data-act="del-cond" data-b="' + b + '" data-c="' + ci + '" title="Remove condition">✕</button></div>';
    }
    function stepsHtml(steps, b) {
        var chips = steps.map(function (x, k) {
            return '<span class="mp-chip mp-chip-step" data-act="edit-step" data-b="' + b + '" data-k="' + k + '" title="Click to change settings">' + esc(x) +
                '<span class="mp-chip-x" data-act="del-step" data-b="' + b + '" data-k="' + k + '" title="Remove step">✕</span></span>';
        }).join('<span class="mp-arrow">→</span>');
        var groups = [];
        STEP_LIST.forEach(function (d) { if (groups.indexOf(d.g) < 0) groups.push(d.g); });
        var add = '<select class="mp-add-step" data-b="' + b + '" data-f="addstep"><option value="">+ step</option>' +
            groups.map(function (g) {
                return '<optgroup label="' + esc(g) + '">' + STEP_LIST.filter(function (d) { return d.g === g; })
                    .map(function (d) { return '<option value="' + d.t + '">' + esc(d.n) + '</option>'; }).join('') + '</optgroup>';
            }).join('') + '</select>';
        return (chips || '<span class="mp-no-steps">No steps</span>') + ' ' + add;
    }
    function outEditor(o, steps, b) {
        var pick = '<select class="mp-out-kind" data-b="' + b + '" data-f="outkind">' +
            OUT_KINDS.map(function (k) { return '<option value="' + k[0] + '"' + (k[0] === o.kind ? ' selected' : '') + '>' + k[1] + '</option>'; }).join('') + '</select>';
        var what;
        if (o.kind === 'column') what = '<select data-b="' + b + '" data-f="outval">' + colOpts(o.value) + '</select>';
        else if (o.kind === 'value') what = '<input data-b="' + b + '" data-f="outval" value="' + esc(o.value) + '" placeholder="Fixed value">';
        else if (o.kind === 'lookup') what = lookupPicker(o, b);
        else what = '<input value="" placeholder="Output left blank" disabled>';
        return '<div class="mp-then-row"><span class="mp-lbl">Output</span>' +
            '<div class="mp-out-what">' + pick + what + '</div>' +
            '<div class="mp-then-steps"><span class="mp-lbl">Then steps</span>' + stepsHtml(steps, b) + '</div></div>' +
            '<div class="mp-step-ed" data-ed="' + b + '"></div>' + (o.kind === 'lookup' ? lookupPreview(o, b) : '');
    }

    /* ---------- lookup tables ---------- */
    function lookupPicker(o, b) {
        var sel = '<select data-b="' + b + '" data-f="outval"><option value="">Select table…</option>' +
            st.tables.map(function (x) { return '<option value="' + x.id + '"' + (String(x.id) === String(o.value) ? ' selected' : '') + '>' + esc(x.name) + '</option>'; }).join('') +
            '<option value="__new">+ New table…</option></select>';
        var on = '<span class="mp-lbl">Match on</span><select data-b="' + b + '" data-f="outon">' + colOpts(o.on) + '</select>';
        return sel + on;
    }
    function lookupPreview(o, b) {
        var tbl = o.value ? st.lkData[o.value] : null;
        var hint = b === 'else'
            ? 'If the value isn\'t in the table, the output isn\'t written and the row fails LKP-008.'
            : 'If the value isn\'t in the table: go to the next branch, or Else.';
        if (!o.value) return '<div class="mp-lk-prev"><span class="mp-hint">Choose a lookup table, or create one with “+ New table…”. ' + esc(hint) + '</span></div>';
        if (!tbl) return '<div class="mp-lk-prev"><span class="mp-hint">Loading table…</span></div>';
        var shown = tbl.values.slice(0, 5);
        return '<div class="mp-lk-prev"><table class="mp-lk-mini"><thead><tr><th>Value in file</th><th>Output value</th></tr></thead><tbody>' +
            (shown.length ? shown.map(function (r) { return '<tr><td>' + esc(r.f) + '</td><td>' + esc(r.o) + '</td></tr>'; }).join('')
                          : '<tr><td colspan="2" class="mp-muted">No values yet</td></tr>') +
            '</tbody></table>' +
            '<div class="mp-lk-meta"><span class="mp-hint">' + tbl.values.length + ' value' + (tbl.values.length === 1 ? '' : 's') + (tbl.values.length > 5 ? ' · showing first 5' : '') + '. ' + esc(hint) + '</span> ' +
            '<span class="mp-link" data-act="lk-edit" data-b="' + b + '">Edit table</span></div></div>';
    }
    function lkNorm(s) { return String(s == null ? '' : s).trim().toLowerCase(); }
    function lkFind(tbl, v) {
        var key = lkNorm(v);
        for (var i = 0; i < tbl.values.length; i++) if (lkNorm(tbl.values[i].f) === key) return tbl.values[i];
        return null;
    }
    function lkToken() {
        var el = root.querySelector('[name=__RequestVerificationToken]') || document.querySelector('[name=__RequestVerificationToken]');
        return el ? el.value : '';
    }
    function lkLoadTable(id, then) {
        if (!id || st.lkData[id] || st.lkLoading[id]) { if (then) then(); return; }
        st.lkLoading[id] = true;
        fetch('/OutputMapping/LookupTableData?clientPackageId=' + st.pkgId + '&lookupTableId=' + id, { headers: { 'X-Requested-With': 'XMLHttpRequest' } })
            .then(function (r) { if (!r.ok) throw new Error('HTTP ' + r.status); return r.json(); })
            .then(function (d) { st.lkData[id] = { id: d.id, name: d.name, values: (d.values || []).map(function (v) { return { f: v.f, o: v.o }; }) }; })
            .catch(function () { st.lkData[id] = { id: id, name: '', values: [] }; })
            .then(function () { delete st.lkLoading[id]; render(); if (then) then(); });
    }
    function lkLoadList() {
        fetch('/OutputMapping/LookupTableList?clientPackageId=' + st.pkgId, { headers: { 'X-Requested-With': 'XMLHttpRequest' } })
            .then(function (r) { if (!r.ok) throw new Error('HTTP ' + r.status); return r.json(); })
            .then(function (a) { st.tables = a || []; render(); })
            .catch(function () { });
        st.cfg.branches.concat([st.cfg.else]).forEach(function (x) { if (x.out.kind === 'lookup' && x.out.value) lkLoadTable(x.out.value); });
    }
    function lkNewName() {
        var n = st.tables.length + 1, name;
        do { name = 'New Table ' + n++; } while (st.tables.some(function (x) { return lkNorm(x.name) === lkNorm(name); }));
        return name;
    }
    function lkOpen(b, id) {
        if (!id) { st.lkEdit = { b: String(b), id: 0, name: lkNewName(), rows: [{ f: '', o: '' }] }; lkRender(); return; }
        lkLoadTable(id, function () {
            var d = st.lkData[id];
            st.lkEdit = { b: String(b), id: +id, name: d.name, rows: d.values.map(function (v) { return { f: v.f, o: v.o }; }) };
            if (!st.lkEdit.rows.length) st.lkEdit.rows.push({ f: '', o: '' });
            lkRender();
        });
    }
    function lkClose() { st.lkEdit = null; lkRender(); }
    function lkRender() {
        var host = st.lkHost, e = st.lkEdit;
        if (!host) return;
        if (!e) { host.style.display = 'none'; host.innerHTML = ''; return; }
        var n = e.rows.filter(function (r) { return String(r.f).trim() !== '' || String(r.o).trim() !== ''; }).length;
        host.style.display = '';
        host.innerHTML =
            '<div class="panel-header"><div><h2>Lookup Table · <span>' + esc(e.name) + '</span></h2>' +
            '<div class="panel-sub">Used by ' + esc(st.name) + ' · ' + n + ' value' + (n === 1 ? '' : 's') + '</div></div>' +
            '<div class="panel-actions"><button type="button" class="btn btn-ghost btn-sm" data-lk="close">Close</button>' +
            '<button type="button" class="btn btn-primary btn-sm" data-lk="save">Save Table</button></div></div>' +
            '<div class="panel-body"><div class="mp-flash" id="mp-lk-flash"></div><div class="mp-lk-layout"><div class="mp-lk-main">' +
            '<div class="field"><label>Table Name</label><input type="text" maxlength="100" data-lkf="name" value="' + esc(e.name) + '"></div>' +
            '<div class="mp-lk-grid"><div class="mp-lbl">Value in file</div><div class="mp-lbl">Output value</div><div></div>' +
            e.rows.map(function (r, i) {
                return '<input type="text" maxlength="500" placeholder="Value in file" data-lkf="f" data-i="' + i + '" value="' + esc(r.f) + '">' +
                    '<input type="text" maxlength="500" placeholder="Output value" data-lkf="o" data-i="' + i + '" value="' + esc(r.o) + '">' +
                    '<button type="button" class="btn btn-ghost btn-sm mp-icon-del" data-lk="del" data-i="' + i + '" title="Remove value">✕</button>';
            }).join('') + '</div>' +
            '<span class="mp-link" data-lk="add">+ Add value</span></div>' +
            '<div class="mp-lk-side"><p class="mp-hint">What happens when a value isn\'t found is set by the mapping\'s next branch or Else.</p>' +
            '<p class="mp-hint">Matching ignores leading and trailing spaces and letter case.</p>' +
            '<p class="mp-hint">Import or export the table as CSV to maintain long lists.</p>' +
            '<div class="mp-lk-btns"><button type="button" class="btn btn-ghost btn-sm" data-lk="import">⬆ Import CSV</button>' +
            '<button type="button" class="btn btn-ghost btn-sm" data-lk="export">⬇ Export CSV</button>' +
            '<input type="file" accept=".csv,text/csv" data-lk="file" hidden></div></div></div></div>';
        if (host.scrollIntoView) host.scrollIntoView({ behavior: 'smooth', block: 'nearest' });
    }
    function lkFlash(msg, ok) {
        var el = st.lkHost.querySelector('#mp-lk-flash');
        if (!el) return;
        el.textContent = msg; el.className = 'mp-flash ' + (ok ? 'ok' : 'err'); el.style.display = 'block';
    }
    function csvParse(text) {
        var rows = [], row = [], cur = '', q = false;
        for (var i = 0; i < text.length; i++) {
            var ch = text[i];
            if (q) {
                if (ch === '"') { if (text[i + 1] === '"') { cur += '"'; i++; } else q = false; } else cur += ch;
            } else if (ch === '"') q = true;
            else if (ch === ',') { row.push(cur); cur = ''; }
            else if (ch === '\n' || ch === '\r') { if (ch === '\r' && text[i + 1] === '\n') i++; row.push(cur); rows.push(row); row = []; cur = ''; }
            else cur += ch;
        }
        if (cur !== '' || row.length) { row.push(cur); rows.push(row); }
        return rows;
    }
    function csvCell(v) { v = String(v == null ? '' : v); return /[",\n\r]/.test(v) ? '"' + v.replace(/"/g, '""') + '"' : v; }
    function lkImport(text) {
        var e = st.lkEdit, rows = csvParse(text).filter(function (r) { return r.length && String(r[0]).trim() !== ''; });
        if (rows.length && lkNorm(rows[0][0]) === 'value in file') rows.shift();
        var have = {};
        e.rows = e.rows.filter(function (r) { return String(r.f).trim() !== '' || String(r.o).trim() !== ''; });
        e.rows.forEach(function (r, i) { have[lkNorm(r.f)] = i; });
        rows.forEach(function (r) {
            var f = String(r[0]).trim(), o = r.length > 1 ? String(r[1]).trim() : '', k = lkNorm(f);
            if (have[k] != null) e.rows[have[k]].o = o; else { have[k] = e.rows.length; e.rows.push({ f: f, o: o }); }
        });
        if (!e.rows.length) e.rows.push({ f: '', o: '' });
        lkRender();
        lkFlash(rows.length + ' row' + (rows.length === 1 ? '' : 's') + ' imported. Press Save Table to keep them.', true);
    }
    function lkExport() {
        var e = st.lkEdit;
        var lines = ['Value in file,Output value'].concat(e.rows.filter(function (r) { return String(r.f).trim() !== ''; })
            .map(function (r) { return csvCell(r.f) + ',' + csvCell(r.o); }));
        var a = document.createElement('a');
        a.href = URL.createObjectURL(new Blob([lines.join('\r\n')], { type: 'text/csv' }));
        a.download = (e.name.replace(/[^A-Za-z0-9 _-]/g, '') || 'lookup') + '.csv';
        document.body.appendChild(a); a.click(); document.body.removeChild(a);
    }
    function lkSave() {
        var e = st.lkEdit, name = String(e.name).trim();
        if (!name) { lkFlash('Enter a table name.', false); return; }
        var rows = e.rows.filter(function (r) { return String(r.f).trim() !== '' || String(r.o).trim() !== ''; });
        var seen = {};
        for (var i = 0; i < rows.length; i++) {
            var k = lkNorm(rows[i].f);
            if (k === '') { lkFlash('Every row needs a value in the file.', false); return; }
            if (seen[k]) { lkFlash('Duplicate value in file: ' + rows[i].f.trim(), false); return; }
            seen[k] = 1;
        }
        var btn = st.lkHost.querySelector('[data-lk="save"]'); if (btn) btn.disabled = true;
        var fd = new FormData();
        fd.append('lookupTableId', e.id); fd.append('clientPackageId', st.pkgId); fd.append('tableName', name);
        fd.append('valuesJson', JSON.stringify(rows.map(function (r) { return { f: r.f.trim(), o: r.o.trim() }; })));
        fd.append('__RequestVerificationToken', lkToken());
        fetch('/OutputMapping/SaveLookupTable', { method: 'POST', body: fd, headers: { 'X-Requested-With': 'XMLHttpRequest' } })
            .then(function (r) {
                return r.json().catch(function () { return { success: false, message: 'Could not save the table (server returned ' + r.status + '). Refresh the page and try again.' }; });
            })
            .then(function (d) {
                if (!d || !d.success) { lkFlash((d && d.message) || 'Could not save the table.', false); return; }
                var vals = rows.map(function (r) { return { f: r.f.trim(), o: r.o.trim() }; });
                st.lkData[d.id] = { id: d.id, name: d.name, values: vals };
                var found = false;
                st.tables.forEach(function (x) { if (x.id === d.id) { x.name = d.name; x.count = d.count; found = true; } });
                if (!found) st.tables.push({ id: d.id, name: d.name, count: d.count });
                st.tables.sort(function (a, b) { return a.name.localeCompare(b.name); });
                var tg = e.b != null ? target(e.b) : null;
                if (tg && tg.out.kind === 'lookup') tg.out.value = String(d.id);
                st.lkEdit = null; lkRender(); render();
                flash('Lookup table saved. Press Apply to keep the mapping.', true);
            })
            .catch(function (x) { lkFlash('Could not save the table: ' + x.message, false); })
            .then(function () { if (btn) btn.disabled = false; });
    }
    function onLkClick(ev) {
        var el = ev.target.closest('[data-lk]');
        if (!el || !st.lkHost.contains(el) || !st.lkEdit) return;
        var a = el.getAttribute('data-lk'), i = parseInt(el.getAttribute('data-i'), 10);
        if (a === 'close') lkClose();
        else if (a === 'save') lkSave();
        else if (a === 'add') { st.lkEdit.rows.push({ f: '', o: '' }); lkRender(); }
        else if (a === 'del') { st.lkEdit.rows.splice(i, 1); if (!st.lkEdit.rows.length) st.lkEdit.rows.push({ f: '', o: '' }); lkRender(); }
        else if (a === 'import') { var fi = st.lkHost.querySelector('[data-lk="file"]'); if (fi) fi.click(); }
        else if (a === 'export') lkExport();
    }
    function onLkInput(ev) {
        var el = ev.target, f = el.getAttribute && el.getAttribute('data-lkf');
        if (!f || !st.lkEdit) return;
        if (f === 'name') st.lkEdit.name = el.value;
        else st.lkEdit.rows[parseInt(el.getAttribute('data-i'), 10)][f] = el.value;
    }
    function onLkChange(ev) {
        var el = ev.target;
        if (el.getAttribute && el.getAttribute('data-lk') === 'file' && el.files && el.files[0] && st.lkEdit) {
            var rd = new FileReader();
            rd.onload = function () { lkImport(String(rd.result || '')); };
            rd.readAsText(el.files[0]);
            el.value = '';
        }
    }
    function branchHtml(br, i) {
        var n = br.when.length;
        var conds = n
            ? '<div class="mp-cond-head"><span class="mp-lbl">When</span>' +
              '<select data-b="' + i + '" data-f="match"><option' + (br.match === 'ALL' ? ' selected' : '') + '>ALL</option><option' + (br.match === 'ANY' ? ' selected' : '') + '>ANY</option></select>' +
              '<span class="mp-lbl mp-lbl-plain">of these are true</span></div>' +
              '<div>' + br.when.map(function (w, ci) { return condRow(i, ci, w); }).join('') + '</div>'
            : '<div class="mp-no-cond">No conditions: applies to every row that reaches this branch</div>';
        return '<div class="mp-branch"><div class="mp-branch-head"><span><span class="mp-tagn">' + (i + 1) + '</span>Branch ' + (i + 1) +
            (n ? ' · ' + n + ' condition' + (n > 1 ? 's' : '') : '') + '</span>' +
            '<button type="button" class="btn btn-ghost btn-sm mp-icon-del" data-act="del-branch" data-b="' + i + '" title="Remove branch">✕</button></div>' +
            '<div class="mp-branch-body">' + conds +
            '<button type="button" class="btn btn-ghost btn-sm" data-act="add-cond" data-b="' + i + '">+ Add condition</button>' +
            outEditor(br.out, br.steps, i) + '</div></div>';
    }
    function render() {
        $('#mpName').textContent = st.name;
        var cfg = st.cfg, hasBr = cfg.branches.length > 0;
        var html = cfg.branches.map(branchHtml).join('');
        html += '<div class="mp-branch mp-branch-else"><div class="mp-branch-head"><span><span class="mp-tagn">Else</span>' +
            'None of the branches above matched</span></div>' +
            '<div class="mp-branch-body">' +
            (hasBr ? '' : '<div class="mp-no-cond">No branches yet: the Else output applies to every row.</div>' +
                '<button type="button" class="btn btn-ghost btn-sm" data-act="add-cond-first">+ Add condition</button>') +
            outEditor(cfg.else.out, cfg.else.steps, 'else') + '</div></div>';
        $('#mpBranches').innerHTML = html;
        if (st.editing) openStepEditor(st.editing.b, st.editing.k);
        renderSamples();
    }

    /* ---------- value helpers (preview engine) ---------- */
    var norm = function (s) { return String(s == null ? '' : s).trim().toLowerCase(); };
    function parseNum(s) {
        var t = String(s == null ? '' : s).replace(/[$,\s]/g, '');
        return /^-?\d*\.?\d+$/.test(t) ? parseFloat(t) : NaN;
    }
    function tidy(n) { return String(parseFloat(n.toPrecision(12))); }
    function pad2(n) { return (n < 10 ? '0' : '') + n; }
    function parseDate(s) {
        s = String(s == null ? '' : s).trim();
        var m, d;
        if ((m = s.match(/^(\d{1,2})\/(\d{1,2})\/(\d{4})$/))) d = new Date(Date.UTC(+m[3], +m[1] - 1, +m[2]));
        else if ((m = s.match(/^(\d{4})-(\d{2})-(\d{2})/))) d = new Date(Date.UTC(+m[1], +m[2] - 1, +m[3]));
        else if ((m = s.match(/^(\d{4})(\d{2})(\d{2})$/))) d = new Date(Date.UTC(+m[1], +m[2] - 1, +m[3]));
        else if (/^\d{5}(\.\d+)?$/.test(s)) d = new Date(Math.round((parseFloat(s) - 25569) * 86400000));
        else return null;
        return isNaN(d.getTime()) ? null : d;
    }
    function fmtDate(d, f) {
        var y = d.getUTCFullYear(), mo = pad2(d.getUTCMonth() + 1), da = pad2(d.getUTCDate());
        if (f === 'YYYY-MM-DD') return y + '-' + mo + '-' + da;
        if (f === 'YYYYMMDD') return '' + y + mo + da;
        return mo + '/' + da + '/' + y;
    }
    function matchPattern(v, pat) {
        if (pat.charAt(0) === '^') { try { return new RegExp(pat).test(v); } catch (e) { return false; } }
        var re = '^' + pat.split('').map(function (ch) {
            return ch === '9' ? '\\d' : ch === 'A' ? '[A-Za-z]' : ch.replace(/[.*+?^${}()|[\]\\\/-]/g, '\\$&');
        }).join('') + '$';
        return new RegExp(re).test(v);
    }
    function evalCond(w, vals) {
        var lhs = String(vals[w.field] == null ? '' : vals[w.field]);
        var rhs = w.kind === 'column' ? String(vals[w.value] == null ? '' : vals[w.value]) : String(w.value == null ? '' : w.value);
        var a, b;
        switch (w.op) {
            case 'equals': return norm(lhs) === norm(rhs);
            case 'does not equal': return norm(lhs) !== norm(rhs);
            case 'is empty': return lhs.trim() === '';
            case 'is not empty': return lhs.trim() !== '';
            case 'is one of': return rhs.split(',').map(norm).indexOf(norm(lhs)) >= 0;
            case 'is not one of': return rhs.split(',').map(norm).indexOf(norm(lhs)) < 0;
            case 'does not match pattern': return !matchPattern(lhs, rhs);
            case 'is before': a = parseDate(lhs); b = parseDate(rhs); return !!(a && b && a < b);
            case 'is after': a = parseDate(lhs); b = parseDate(rhs); return !!(a && b && a > b);
            case 'is after today': a = parseDate(lhs); return !!(a && a.getTime() > Date.now());
            case 'is greater than': a = parseNum(lhs); b = parseNum(rhs); return !isNaN(a) && !isNaN(b) && a > b;
            case 'is less than': a = parseNum(lhs); b = parseNum(rhs); return !isNaN(a) && !isNaN(b) && a < b;
            case 'is not a valid date': return !parseDate(lhs);
            case 'is longer than': return lhs.length > (parseInt(rhs, 10) || 0);
            case 'is not N digits (dashes ignored)': a = lhs.replace(/-/g, ''); return !(/^\d+$/.test(a) && a.length === (parseInt(rhs, 10) || 0));
            case 'is not a number ($ and , ignored)': return isNaN(parseNum(lhs));
        }
        return false;
    }
    function branchMatches(br, vals) {
        if (!br.when.length) return true;
        var f = function (w) { return evalCond(w, vals); };
        return br.match === 'ANY' ? br.when.some(f) : br.when.every(f);
    }

    /* ---------- conversion steps (preview) ---------- */
    function parseStep(x) {
        for (var i = 0; i < STEP_LIST.length; i++) {
            var o = STEP_LIST[i].p(x);
            if (o) return Object.assign({ t: STEP_LIST[i].t }, o);
        }
        return { t: 'other', label: x };
    }
    function labelStep(o) { return o.t === 'other' ? o.label : STEP_BY[o.t].l(o); }
    function applyStep(label, v, vals) {
        var o = parseStep(label), s = String(v == null ? '' : v), n, d, i;
        var needNum = function () { n = parseNum(s); return isNaN(n) ? { fail: 'not a number' } : null; };
        var bad;
        switch (o.t) {
            case 'trim':
                if (o.side === 'leading') s = s.replace(/^\s+/, ''); else if (o.side === 'trailing') s = s.replace(/\s+$/, ''); else s = s.trim();
                return { v: o.inner ? s.replace(/\s+/g, ' ') : s };
            case 'collapse': return { v: s.replace(/\s+/g, ' ') };
            case 'accents': return { v: s.normalize('NFD').replace(/[̀-ͯ]/g, '') };
            case 'nonprint': return { v: s.replace(/[\u0000-\u001f\u007f-\u009f​-‍﻿]/g, '') };
            case 'remove': return { v: s.split('').filter(function (ch) { return o.chars.indexOf(ch) < 0; }).join('') };
            case 'keep': return { v: s.replace(o.what === 'digits' ? /\D/g : o.what === 'letters' ? /[^A-Za-z]/g : /[^A-Za-z0-9]/g, '') };
            case 'case':
                if (o.mode === 'Uppercase') return { v: s.toUpperCase() };
                if (o.mode === 'Lowercase') return { v: s.toLowerCase() };
                return { v: s.toLowerCase().replace(/(^|[\s\-'])([a-z])/g, function (m, a, b) { return a + b.toUpperCase(); })
                    .replace(/\bMc([a-z])/g, function (m, c) { return 'Mc' + c.toUpperCase(); }) };
            case 'replace': return { v: s === o.from ? o.to : s };
            case 'replacelist':
                String(o.pairs).split(';').forEach(function (p) {
                    var k = p.indexOf('=');
                    if (k > 0 && s === p.slice(0, k).trim()) { s = p.slice(k + 1).trim(); k = -1; }
                });
                return { v: s };
            case 'pattern':
                d = s.replace(/\D/g, ''); n = (String(o.pat).match(/9/g) || []).length;
                if (d.length !== n) return { fail: 'digit count does not fit pattern' };
                i = 0; return { v: String(o.pat).replace(/9/g, function () { return d.charAt(i++); }) };
            case 'affix': return { v: o.pos === 'prefix' ? o.txt + s : s + o.txt };
            case 'pad': n = parseInt(o.len, 10) || 0; while (s.length < n) s = (o.ch || ' ').charAt(0) + s; return { v: s };
            case 'padright': n = parseInt(o.len, 10) || 0; while (s.length < n) s = s + (o.ch || ' ').charAt(0); return { v: s };
            case 'numfmt':
                if ((bad = needNum())) return bad;
                s = n.toFixed(parseInt(o.dp, 10) || 0);
                return { v: o.sep === 'yes' ? s.replace(/\B(?=(\d{3})+(?!\d))/g, ',') : s };
            case 'decimal': if ((bad = needNum())) return bad; return { v: n.toFixed(parseInt(o.places, 10) || 0) };
            case 'round':
                if ((bad = needNum())) return bad;
                d = Math.pow(10, parseInt(o.dp, 10) || 0);
                return { v: ((o.how === 'up' ? Math.ceil(n * d) : o.how === 'down' ? Math.floor(n * d) : Math.round(n * d)) / d).toFixed(parseInt(o.dp, 10) || 0) };
            case 'multiply': if ((bad = needNum())) return bad; return { v: tidy(n * parseFloat(o.n)) };
            case 'divide':
                if ((bad = needNum())) return bad;
                if (!parseFloat(o.n)) return { fail: 'divide by zero' };
                return { v: tidy(n / parseFloat(o.n)) };
            case 'add': if ((bad = needNum())) return bad; return { v: tidy(n + parseFloat(o.n)) };
            case 'abs': if ((bad = needNum())) return bad; return { v: tidy(Math.abs(n)) };
            case 'negate': if ((bad = needNum())) return bad; return { v: tidy(-n) };
            case 'mulcol':
                if ((bad = needNum())) return bad;
                d = parseNum(vals[o.col]); if (isNaN(d)) return { fail: 'not a number' };
                return { v: tidy(n * d) };
            case 'date':
                d = parseDate(s); if (!d) return { fail: 'not a valid date' };
                return { v: fmtDate(d, o.to) };
            case 'adddate':
                d = parseDate(s); if (!d) return { fail: 'not a valid date' };
                n = parseInt(o.n, 10) || 0;
                if (o.unit === 'days') d.setUTCDate(d.getUTCDate() + n);
                else if (o.unit === 'months') d.setUTCMonth(d.getUTCMonth() + n);
                else d.setUTCFullYear(d.getUTCFullYear() + n);
                return { v: fmtDate(d, 'MM/DD/YYYY') };
            case 'monthedge':
                d = parseDate(s); if (!d) return { fail: 'not a valid date' };
                if (o.which === 'Last day of the month') d = new Date(Date.UTC(d.getUTCFullYear(), d.getUTCMonth() + 1, 0));
                else if (o.which === 'First day of the next month') d = new Date(Date.UTC(d.getUTCFullYear(), d.getUTCMonth() + 1, 1));
                else d = new Date(Date.UTC(d.getUTCFullYear(), d.getUTCMonth(), 1));
                return { v: fmtDate(d, 'MM/DD/YYYY') };
            case 'age': case 'service':
                d = parseDate(s); i = parseDate(o.asof); if (!d || !i) return { fail: 'not a valid date' };
                n = i.getUTCFullYear() - d.getUTCFullYear();
                if (i.getUTCMonth() < d.getUTCMonth() || (i.getUTCMonth() === d.getUTCMonth() && i.getUTCDate() < d.getUTCDate())) n--;
                return { v: String(Math.max(n, 0)) };
            case 'combine':
                return { v: [s, String(vals[o.col] == null ? '' : vals[o.col])].filter(function (x) { return x !== ''; }).join(o.sep) };
            case 'split':
                d = s.split(o.sep); n = parseInt(o.part, 10) || 1;
                if (n > d.length) return { fail: 'part does not exist' };
                return { v: d[n - 1].trim() };
            case 'part':
                i = parseInt(o.start, 10) || 1; n = parseInt(o.len, 10) || 0;
                if (s.length < i - 1 + n) return { fail: 'value too short' };
                return { v: s.substr(i - 1, n) };
            case 'default': return { v: s.trim() === '' ? o.val : s };
            case 'coalesce': return { v: s.trim() === '' ? String(vals[o.col] == null ? '' : vals[o.col]) : s };
            case 'failif':
                if (o.when === 'empty' && s.trim() === '') return { fail: 'empty' };
                if (o.when === 'not a number' && isNaN(parseNum(s))) return { fail: 'not a number' };
                if (o.when === 'not a valid date' && !parseDate(s)) return { fail: 'not a valid date' };
                return { v: s };
        }
        return { v: s };
    }
    function produce(out, steps, vals) {
        if (out.kind === 'blank') return { text: '(not written)', none: true };
        var v;
        if (out.kind === 'lookup') {
            var tbl = out.value ? st.lkData[out.value] : null;
            if (!tbl) return { text: '(no table)', none: true };
            var hit = lkFind(tbl, vals[out.on]);
            if (!hit) return { text: '(not written) · row fails LKP-008', none: true, fail: true, miss: true };
            v = hit.o;
        } else v = out.kind === 'column' ? vals[out.value] : out.value;
        v = v == null ? '' : String(v);
        for (var k = 0; k < steps.length; k++) {
            var r = applyStep(steps[k], v, vals);
            if (r.fail) return { text: '(row fails: ' + r.fail + ')', none: true, fail: true };
            v = r.v;
        }
        return { text: v === '' ? '(blank)' : v, none: v === '' };
    }
    function runMapping(vals) {
        var br = st.cfg.branches;
        for (var k = 0; k < br.length; k++) {
            if (branchMatches(br[k], vals)) {
                var pr = produce(br[k].out, br[k].steps, vals);
                if (pr.miss) continue;               // value not in the lookup table: go to the next branch, or Else
                return { used: 'Branch ' + (k + 1), res: pr };
            }
        }
        return { used: 'Else', res: produce(st.cfg.else.out, st.cfg.else.steps, vals) };
    }

    /* ---------- sample rows ---------- */
    function sampleCols() {
        var set = [];
        var add = function (c) { if (c && set.indexOf(c) < 0) set.push(c); };
        var cfg = st.cfg;
        cfg.branches.forEach(function (b) {
            b.when.forEach(function (w) { add(w.field); if (w.kind === 'column') add(w.value); });
        });
        cfg.branches.concat([cfg.else]).forEach(function (t) {
            if (t.out.kind === 'column') add(t.out.value);
            if (t.out.kind === 'lookup') add(t.out.on);
            t.steps.forEach(function (x) { var o = parseStep(x); if (o.col) add(o.col); });
        });
        return set;
    }
    function typeOf(c) {
        var f = st.cols.filter(function (x) { return x.name === c; })[0];
        return f ? f.dataType : 'String';
    }
    function defaultVal(c) {
        var t = typeOf(c);
        return t === 'Number' ? '100' : t === 'Date' ? '2026-01-15' : t === 'Boolean' ? 'Y' : 'Sample';
    }
    function satisfy(w, vals) {
        var v = w.kind === 'column' ? '' : w.value;
        switch (w.op) {
            case 'equals': vals[w.field] = v; break;
            case 'is one of': vals[w.field] = String(v).split(',')[0].trim(); break;
            case 'does not equal': case 'is not one of': vals[w.field] = 'Other'; break;
            case 'is empty': vals[w.field] = ''; break;
            case 'is greater than': vals[w.field] = tidy((parseNum(v) || 0) + 1); break;
            case 'is less than': vals[w.field] = tidy((parseNum(v) || 0) - 1); break;
            case 'is longer than': vals[w.field] = new Array((parseInt(v, 10) || 0) + 2).join('x'); break;
            case 'is not a valid date': case 'is not a number ($ and , ignored)': vals[w.field] = 'abc'; break;
            case 'does not match pattern': vals[w.field] = 'abc'; break;
            default: break;
        }
    }
    function sampleRows() {
        var cols = sampleCols(), cfg = st.cfg, rows = [];
        var base = function () { var v = {}; cols.forEach(function (c) { v[c] = defaultVal(c); }); return v; };
        cfg.branches.forEach(function (b) {
            var v = base();
            b.when.forEach(function (w) { satisfy(w, v); });
            if (b.out.kind === 'lookup' && b.out.on) {
                var lt = b.out.value ? st.lkData[b.out.value] : null;
                if (lt && lt.values.length) v[b.out.on] = lt.values[0].f;
            }
            rows.push(v);
        });
        var e = base();
        cfg.branches.forEach(function (b) {
            b.when.forEach(function (w) { if (w.op === 'equals' || w.op === 'is one of') e[w.field] = 'Other'; });
        });
        cfg.branches.forEach(function (b) { if (b.out.kind === 'lookup' && b.out.on) e[b.out.on] = 'Other'; });
        rows.push(e);
        return { cols: cols, rows: rows };
    }
    function renderSamples() {
        var s = sampleRows();
        var head = '<thead><tr>' + s.cols.map(function (c) { return '<th>' + esc(c) + ' (received)</th>'; }).join('') +
            '<th>Branch Used</th><th>' + esc(st.name) + ' (output)</th></tr></thead>';
        var body = '<tbody>' + s.rows.map(function (vals) {
            var r = runMapping(vals);
            return '<tr>' + s.cols.map(function (c) {
                var v = vals[c];
                return '<td>' + (v === '' || v == null ? '<span class="mp-muted">(blank)</span>' : '<code>' + esc(String(v).replace(/ /g, '·')) + '</code>') + '</td>';
            }).join('') +
                '<td><span class="mp-hit' + (r.used === 'Else' ? ' mp-hit-else' : '') + '">' + esc(r.used) + '</span></td>' +
                '<td class="mp-outv' + (r.res.fail ? ' mp-outv-fail' : r.res.none ? ' mp-outv-none' : '') + '">' + esc(r.res.text) + '</td></tr>';
        }).join('') + '</tbody>';
        $('#mpSamples').innerHTML = head + body;
    }

    /* ---------- step editor ---------- */
    function openStepEditor(b, k) {
        root.querySelectorAll('.mp-step-ed').forEach(function (e) { e.innerHTML = ''; });
        var tg = target(b);
        if (!tg || tg.steps[k] == null) { st.editing = null; return; }
        st.editing = { b: String(b), k: k };
        var o = parseStep(tg.steps[k]), d = STEP_BY[o.t];
        var f = '';
        if (!d) f = '<span class="mp-hint">No settings for this step.</span>';
        else if (!d.f.length) f = '<span class="mp-hint">No settings needed.</span>';
        else f = d.f.map(function (fd) {
            var key = fd[0], label = fd[1], kind = fd[2], opts = fd[3], id = 'mpsf_' + key, v = o[key], ctl;
            if (kind === 'chk') return '<label class="mp-ck"><input type="checkbox" id="' + id + '"' + (v ? ' checked' : '') + '> ' + esc(label) + '</label>';
            if (kind === 'sel') ctl = '<select id="' + id + '">' + opts.map(function (x) { return '<option value="' + esc(x[0]) + '"' + (x[0] === v ? ' selected' : '') + '>' + esc(x[1]) + '</option>'; }).join('') + '</select>';
            else if (kind === 'col') ctl = '<select id="' + id + '">' + colOpts(v) + '</select>';
            else ctl = '<input id="' + id + '" value="' + esc(q2(v)) + '" class="' + (kind === 'num' ? 'mp-w-num' : 'mp-w-text') + '">';
            return '<label>' + esc(label) + '</label>' + ctl;
        }).join('');
        if (d && d.pre) {
            f += '<span class="mp-presets">' + d.pre.map(function (p) {
                return '<span class="mp-link" data-act="preset" data-key="' + d.f[0][0] + '" data-v="' + esc(p[0]) + '">' + esc(p[1]) + '</span>';
            }).join(' · ') + '</span>';
        }
        if (d && d.h) f += '<div class="mp-hint mp-hint-full">' + esc(d.h) + '</div>';
        var holder = root.querySelector('.mp-step-ed[data-ed="' + b + '"]');
        if (!holder) return;
        holder.innerHTML = '<div class="mp-step-form"><div class="mp-sf-head"><strong>Step ' + (k + 1) + ' · ' + esc(d ? d.n : o.label) +
            (d ? ' <span class="mp-sf-group">' + esc(d.g) + '</span>' : '') + '</strong>' +
            '<span><span class="mp-link" data-act="step-move" data-b="' + b + '" data-k="' + k + '" data-d="-1">← Earlier</span> · ' +
            '<span class="mp-link" data-act="step-move" data-b="' + b + '" data-k="' + k + '" data-d="1">Later →</span></span></div>' +
            '<div class="mp-sf-body">' + f + '</div>' +
            '<div class="mp-sf-actions"><button type="button" class="btn btn-ghost btn-sm" data-act="step-cancel">Cancel</button>' +
            '<button type="button" class="btn btn-primary btn-sm" data-act="step-apply" data-b="' + b + '" data-k="' + k + '" data-t="' + o.t + '">Apply</button></div></div>';
    }
    function saveStep(b, k, t) {
        var d = STEP_BY[t];
        if (d) {
            var o = { t: t };
            d.f.forEach(function (fd) {
                var el = root.querySelector('#mpsf_' + fd[0]);
                o[fd[0]] = fd[2] === 'chk' ? el.checked : el.value;
            });
            target(b).steps[k] = d.l(o);
        }
        st.editing = null;
        render();
    }

    /* ---------- save ---------- */
    function flash(msg, ok) {
        var el = $('#mp-flash');
        if (!el) return;
        el.textContent = msg; el.className = 'mp-flash ' + (ok ? 'ok' : 'err'); el.style.display = 'block';
        clearTimeout(flash.t);
        flash.t = setTimeout(function () { el.style.display = 'none'; }, 3500);
    }
    function validate() {
        for (var i = 0; i < st.cfg.branches.length; i++) {
            var b = st.cfg.branches[i];
            for (var c = 0; c < b.when.length; c++) {
                var w = b.when[c];
                if (!w.field) return 'Branch ' + (i + 1) + ': choose a column for each condition.';
                if (NO_RHS.indexOf(w.op) < 0 && String(w.value).trim() === '') return 'Branch ' + (i + 1) + ': enter a value for each condition.';
            }
        }
        var all = st.cfg.branches.concat([st.cfg.else]);
        for (var j = 0; j < all.length; j++) {
            if (all[j].out.kind === 'lookup' && (!all[j].out.value || !all[j].out.on)) return (j < st.cfg.branches.length ? 'Branch ' + (j + 1) : 'Else') + ': choose the lookup table and the column to match on.';
            if (all[j].out.kind === 'column' && !all[j].out.value) return (j < st.cfg.branches.length ? 'Branch ' + (j + 1) : 'Else') + ': choose the output column.';
        }
        return '';
    }
    function apply() {
        var err = validate();
        if (err) { flash(err, false); return; }
        var btn = root.querySelector('[data-act="apply"]');
        if (btn) { btn.disabled = true; }
        var tokenEl = root.querySelector('[name=__RequestVerificationToken]') || document.querySelector('[name=__RequestVerificationToken]');
        var fd = new FormData();
        fd.append('outputColumnId', st.colId);
        fd.append('configJson', toJson());
        fd.append('__RequestVerificationToken', tokenEl ? tokenEl.value : '');
        fetch('/OutputMapping/SaveMapping', { method: 'POST', body: fd, headers: { 'X-Requested-With': 'XMLHttpRequest' } })
            .then(function (r) { return r.json().catch(function () { return { success: false }; }); })
            .then(function (d) { flash(d && d.success ? 'Mapping saved.' : 'Could not save the mapping.', !!(d && d.success)); if (d && d.success && window.refreshOcList) { window.refreshOcList(); } })
            .catch(function (e) { flash('Could not save the mapping: ' + e.message, false); })
            .then(function () { if (btn) btn.disabled = false; });
    }

    /* ---------- events ---------- */
    function onClick(e) {
        var el = e.target.closest('[data-act]');
        if (!el || !root.contains(el)) return;
        var act = el.getAttribute('data-act'), b = el.getAttribute('data-b'), k = parseInt(el.getAttribute('data-k'), 10);
        var c = parseInt(el.getAttribute('data-c'), 10);
        switch (act) {
            case 'add-branch': st.cfg.branches.push({ match: 'ALL', when: [], out: { kind: 'value', value: '' }, steps: [] }); st.editing = null; render(); break;
            case 'del-branch': st.cfg.branches.splice(+b, 1); st.editing = null; render(); break;
            case 'add-cond-first':
                // Start Branch 1 with one condition; it begins with the same output and steps as the "Always" card.
                st.cfg.branches.push({
                    match: 'ALL',
                    when: [{ field: st.cols.length ? st.cols[0].name : '', op: 'equals', kind: 'value', value: '' }],
                    out: { kind: st.cfg.else.out.kind, value: st.cfg.else.out.value },
                    steps: st.cfg.else.steps.slice()
                });
                st.editing = null; render(); break;
            case 'add-cond': target(b).when.push({ field: st.cols.length ? st.cols[0].name : '', op: 'equals', kind: 'value', value: '' }); render(); break;
            case 'del-cond': target(b).when.splice(c, 1); render(); break;
            case 'lk-edit': if (target(b).out.value) lkOpen(b, target(b).out.value); break;
            case 'edit-step': openStepEditor(b, k); break;
            case 'del-step': e.stopPropagation(); target(b).steps.splice(k, 1); st.editing = null; render(); break;
            case 'step-cancel': st.editing = null; root.querySelectorAll('.mp-step-ed').forEach(function (x) { x.innerHTML = ''; }); break;
            case 'step-apply': saveStep(b, k, el.getAttribute('data-t')); break;
            case 'step-move':
                var st2 = target(b).steps, j = k + parseInt(el.getAttribute('data-d'), 10);
                if (j >= 0 && j < st2.length) { var tmp = st2[k]; st2[k] = st2[j]; st2[j] = tmp; st.editing = { b: String(b), k: j }; render(); }
                break;
            case 'preset':
                var inp = root.querySelector('#mpsf_' + el.getAttribute('data-key'));
                if (inp) inp.value = el.getAttribute('data-v');
                break;
            case 'apply': apply(); break;
        }
    }
    function onChange(e) {
        var el = e.target, f = el.getAttribute && el.getAttribute('data-f');
        if (!f || !root.contains(el)) return;
        var b = el.getAttribute('data-b'), c = parseInt(el.getAttribute('data-c'), 10), t = b == null ? null : target(b);
        switch (f) {
            case 'match': t.match = el.value; break;
            case 'field': t.when[c].field = el.value; break;
            case 'op':
                t.when[c].op = el.value;
                if (NO_RHS.indexOf(el.value) >= 0) t.when[c].value = '';
                render(); return;
            case 'kind': t.when[c].kind = el.value === 'Column' ? 'column' : 'value'; t.when[c].value = t.when[c].kind === 'column' && st.cols.length ? st.cols[0].name : ''; render(); return;
            case 'value': t.when[c].value = el.value; break;
            case 'outkind':
                t.out = el.value === 'column' ? { kind: 'column', value: st.cols.length ? st.cols[0].name : '' }
                    : el.value === 'lookup' ? { kind: 'lookup', value: '', on: st.cols.length ? st.cols[0].name : '' }
                    : { kind: el.value, value: '' };
                render(); return;
            case 'outval':
                if (t.out.kind === 'lookup') {
                    if (el.value === '__new') { render(); lkOpen(b, 0); return; }
                    t.out.value = el.value;
                    if (el.value) { lkLoadTable(el.value); }
                    render(); return;
                }
                t.out.value = el.value; break;
            case 'outon': t.out.on = el.value; break;
            case 'addstep':
                if (!el.value) return;
                var d = STEP_BY[el.value];
                t.steps.push(d.l(Object.assign({ t: d.t }, d.d)));
                st.editing = { b: String(b), k: t.steps.length - 1 };
                render(); return;
        }
        renderSamples();
    }
    function onInput(e) {
        var el = e.target, f = el.getAttribute && el.getAttribute('data-f');
        if (!f || el.tagName !== 'INPUT' || !root.contains(el)) return;
        var b = el.getAttribute('data-b'), c = parseInt(el.getAttribute('data-c'), 10), t = target(b);
        if (f === 'value') t.when[c].value = el.value;
        else if (f === 'outval') t.out.value = el.value;
        renderSamples();
    }

    /* ---------- public API ---------- */
    function mount(panel) {
        root = panel;
        var dataEl = panel.querySelector('#oc-map-data');
        if (!dataEl) return;
        var d = JSON.parse(dataEl.textContent);
        st = {
            colId: d.outputColumnId, pkgId: d.clientPackageId, name: d.name, type: d.columnType, srcField: d.sourceField,
            cols: (d.columns || []).map(function (c) { return { name: c.name, dataType: c.dataType }; }), editing: null,
            tables: [], lkData: {}, lkLoading: {}, lkEdit: null, lkHost: null
        };
        st.cfg = parseConfig(d.config);
        // Lookup Table section: its own panel below the mapping panel
        st.lkHost = document.createElement('div');
        st.lkHost.className = 'panel mp-lk-panel';
        st.lkHost.style.display = 'none';
        panel.parentNode.insertBefore(st.lkHost, panel.nextSibling);
        st.lkHost.addEventListener('click', onLkClick);
        st.lkHost.addEventListener('input', onLkInput);
        st.lkHost.addEventListener('change', onLkChange);
        panel.addEventListener('click', onClick);
        panel.addEventListener('change', onChange);
        panel.addEventListener('input', onInput);
        render();
        lkLoadList();
    }

    window.OcMap = { mount: mount };
})();
