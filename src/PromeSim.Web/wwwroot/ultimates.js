(() => {
  const DUTIES = [
    { key: 'ucob', name: '绝巴哈', fullName: '巴哈姆特绝境战', level: 70 },
    { key: 'uwu', name: '绝神兵', fullName: '究极神兵绝境战', level: 70 },
    { key: 'tea', name: '绝亚', fullName: '亚历山大绝境战', level: 80 },
    { key: 'dsr', name: '绝龙诗', fullName: '幻想龙诗绝境战', level: 90 },
    { key: 'top', name: '绝欧', fullName: '欧米茄绝境验证战', level: 90 },
    { key: 'fru', name: '绝伊甸', fullName: '光暗未来绝境战', level: 100 },
    { key: 'dmu', name: '绝妖星', fullName: '妖星乱舞绝境战', level: 100 },
    { key: 'custom', name: '自定义', fullName: '自定义副本', level: 100 },
  ];

  const LEVEL_PRESETS = {
    70: { skillSpeed: 364, criticalHit: 1500, directHit: 800, determination: 1100, tenacity: 550, opener: 'lv70' },
    80: { skillSpeed: 380, criticalHit: 1900, directHit: 1000, determination: 1450, tenacity: 600, opener: 'lv80' },
    90: { skillSpeed: 400, criticalHit: 2400, directHit: 1200, determination: 1800, tenacity: 700, opener: 'lv90' },
    100: { skillSpeed: 420, criticalHit: 2850, directHit: 1350, determination: 2100, tenacity: 750, opener: 'lv100' },
  };

  const state = {
    job: 'WAR',
    adapters: [],
    adapterId: null,
    timelines: [],
    activeDuty: 'dmu',
    activeTimelineId: null,
    doc: null,
    lastSim: null,
    zoomPxPerSec: 24,
  };

  const $ = (id) => document.getElementById(id);

  function showToast(msg, ms = 2400) {
    const el = $('toast');
    el.textContent = msg;
    el.classList.remove('hidden');
    clearTimeout(showToast._t);
    showToast._t = setTimeout(() => el.classList.add('hidden'), ms);
  }

  function esc(s) {
    return String(s ?? '').replace(/[&<>"']/g, (m) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[m]));
  }

  function fmtMinSec(sec) {
    const s = Math.max(0, Math.round(sec || 0));
    const m = Math.floor(s / 60);
    const r = s % 60;
    return `${m}:${String(r).padStart(2, '0')}`;
  }

  async function api(url, method = 'GET', body = null) {
    const opts = body == null
      ? { method }
      : { method, headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) };
    const res = await fetch(url, opts);
    const data = await res.json();
    if (!res.ok) throw new Error(data?.error || `HTTP ${res.status}`);
    return data;
  }

  function openDrawer(drawerId) {
    $('timelineDrawer').classList.add('hidden');
    $('statsDrawer').classList.add('hidden');
    $('drawerBackdrop').classList.remove('hidden');
    $(drawerId).classList.remove('hidden');
  }

  function closeDrawers() {
    $('drawerBackdrop').classList.add('hidden');
    $('timelineDrawer').classList.add('hidden');
    $('statsDrawer').classList.add('hidden');
  }

  function switchDrawerTab(tab) {
    document.querySelectorAll('.d-tab').forEach((b) => b.classList.toggle('active', b.dataset.dtab === tab));
    ['dt', 'ph', 'bf'].forEach((k) => $(`dtab-${k}`).classList.toggle('hidden', k !== tab));
  }

  function applyLevelPreset(lv, syncOpener = true) {
    const preset = LEVEL_PRESETS[lv] || LEVEL_PRESETS[100];
    $('stSks').value = preset.skillSpeed;
    $('stCrit').value = preset.criticalHit;
    $('stDh').value = preset.directHit;
    $('stDet').value = preset.determination;
    $('stTen').value = preset.tenacity;
    if (syncOpener) $('acrOpener').value = preset.opener;
  }

  function readStats(level) {
    return {
      level: Number(level) || 100,
      skillSpeed: Number($('stSks').value) || 420,
      criticalHit: Number($('stCrit').value) || 2850,
      directHit: Number($('stDh').value) || 1350,
      determination: Number($('stDet').value) || 2100,
      tenacity: Number($('stTen').value) || 750,
      networkLockTaxMs: 50,
      includeAutoAttacks: $('stAuto').checked,
    };
  }

  function readAcr() {
    return {
      opener: $('acrOpener').value || 'default',
      enablePotion: $('acrPotion').checked,
    };
  }

  function getDutyOfTimeline(t) {
    return t.dutyKey && DUTIES.some((d) => d.key === t.dutyKey) ? t.dutyKey : 'custom';
  }

  function renderDutyStrip() {
    const counts = new Map(DUTIES.map((d) => [d.key, 0]));
    for (const t of state.timelines) {
      const k = getDutyOfTimeline(t);
      counts.set(k, (counts.get(k) || 0) + 1);
    }

    $('dutyStrip').innerHTML = DUTIES.map((d) => {
      const active = state.activeDuty === d.key ? 'active' : '';
      const cnt = counts.get(d.key) || 0;
      return `
        <button type="button" class="duty-pill ${active}" data-duty="${d.key}" title="${esc(d.fullName)}">
          <span>${esc(d.name)}</span>
          <span class="lv-tag">Lv${d.level}</span>
          <span class="sub">(${cnt})</span>
        </button>`;
    }).join('');
  }

  function renderKillPills() {
    const items = state.timelines
      .filter((t) => getDutyOfTimeline(t) === state.activeDuty)
      .sort((a, b) => a.durationSec - b.durationSec);

    if (items.length === 0) {
      $('killPills').innerHTML = '<span class="sub">暂无时间轴，点右上角「＋ 新建副本」即可创建</span>';
      return;
    }

    $('killPills').innerHTML = items.map((t) => {
      const active = state.activeTimelineId === t.id ? 'active' : '';
      return `
        <button type="button" class="kill-pill ${active}" data-id="${esc(t.id)}" title="${esc(t.name)}">
          ${fmtMinSec(t.durationSec)} · 输出${Math.round(t.uptimePct)}% · ${t.downtimeCount}天
        </button>`;
    }).join('');
  }

  function renderEditorFromDoc() {
    const d = state.doc;
    if (!d) return;
    $('edId').value = d.id || '';
    $('edName').value = d.name || '';
    $('edLevel').value = String([70, 80, 90, 100].includes(d.level) ? d.level : 100);
    $('edBadge').textContent = `Lv${d.level || 100}`;
    $('edDuration').value = Math.round((d.durationSec || 480) * 10) / 10;
    $('quickDurInput').value = Math.round(d.durationSec || 480);
    $('edDutyKey').value = DUTIES.some((x) => x.key === d.dutyKey) ? d.dutyKey : 'custom';
    $('edDelayPeriodic').checked = Boolean(d.delayPeriodicPartyBuffsAcrossDowntime);

    $('edDowntimesBody').innerHTML = (d.downtimes || []).map((dt, i) => `
      <tr data-i="${i}">
        <td><input type="number" step="0.1" class="dt-s" value="${dt.startSec}" /></td>
        <td><input type="number" step="0.1" class="dt-e" value="${dt.endSec}" /></td>
        <td><input type="text" class="dt-l" value="${esc(dt.label)}" /></td>
        <td>
          <select class="dt-k">
            <option value="Untargetable" ${dt.kind !== 'CutsceneStun' ? 'selected' : ''}>可准备</option>
            <option value="CutsceneStun" ${dt.kind === 'CutsceneStun' ? 'selected' : ''}>硬直</option>
          </select>
        </td>
        <td style="text-align:center"><input type="checkbox" class="dt-c" ${dt.clearsTargetDebuffs !== false ? 'checked' : ''} style="width:auto" /></td>
        <td><button type="button" class="mini-btn del-dt" data-i="${i}">✕</button></td>
      </tr>`).join('') || '<tr><td colspan="6" class="empty">无上天停手</td></tr>';

    $('edPhasesBody').innerHTML = (d.phases || []).map((ph, i) => `
      <tr data-i="${i}">
        <td><input type="number" step="0.1" class="ph-s" value="${ph.startSec}" /></td>
        <td><input type="number" step="0.1" class="ph-e" value="${ph.endSec}" /></td>
        <td><input type="text" class="ph-n" value="${esc(ph.name)}" /></td>
        <td><input type="number" step="0.05" class="ph-w" value="${ph.damageWeight ?? 1.0}" /></td>
        <td style="text-align:center"><input type="checkbox" class="ph-c" ${ph.clearsTargetDebuffsOnStart ? 'checked' : ''} style="width:auto" /></td>
        <td><button type="button" class="mini-btn del-ph" data-i="${i}">✕</button></td>
      </tr>`).join('') || '<tr><td colspan="6" class="empty">默认单阶段 (权重 1.0)</td></tr>';

    $('edTargetsBody').innerHTML = (d.targetCounts || []).map((tc, i) => `
      <tr data-i="${i}">
        <td><input type="number" step="0.1" class="tc-s" value="${tc.startSec}" /></td>
        <td><input type="number" min="1" max="10" class="tc-c" value="${tc.targetCount}" /></td>
        <td><button type="button" class="mini-btn del-tc" data-i="${i}">✕</button></td>
      </tr>`).join('') || '<tr><td colspan="3" class="empty">默认 1 目标</td></tr>';

    const bfCount = (d.explicitPartyBuffs || []).length;
    $('edBuffCountSub').textContent = bfCount > 0 ? `共 ${bfCount} 条实测团辅` : '未设实测团辅（自动 2m 周期）';
    $('edBuffsBody').innerHTML = (d.explicitPartyBuffs || []).map((bf, i) => `
      <tr data-i="${i}">
        <td><input type="number" class="bf-id" value="${bf.statusId}" /></td>
        <td><input type="text" class="bf-n" value="${esc(bf.name)}" /></td>
        <td><input type="number" step="0.1" class="bf-s" value="${bf.startSec}" /></td>
        <td><input type="number" step="0.1" class="bf-e" value="${bf.endSec}" /></td>
        <td><input type="number" step="0.01" class="bf-m" value="${bf.damageMultiplier ?? 1.0}" /></td>
        <td><button type="button" class="mini-btn del-bf" data-i="${i}">✕</button></td>
      </tr>`).join('') || '<tr><td colspan="6" class="empty">自动 2m 周期团辅</td></tr>';
  }

  function syncDocFromEditor() {
    if (!state.doc) return null;
    const d = state.doc;
    d.id = $('edId').value.trim();
    d.name = $('edName').value.trim() || '自定义副本';
    d.level = Number($('edLevel').value) || 100;
    d.durationSec = Math.max(15, Number($('edDuration').value) || 480);
    d.dutyKey = $('edDutyKey').value || 'custom';
    const dutyMeta = DUTIES.find((x) => x.key === d.dutyKey);
    d.dutyName = dutyMeta ? dutyMeta.fullName : '自定义副本';
    d.category = d.dutyKey === 'custom' ? 'Custom' : 'Ultimate';
    d.delayPeriodicPartyBuffsAcrossDowntime = $('edDelayPeriodic').checked;

    d.downtimes = Array.from($('edDowntimesBody').querySelectorAll('tr[data-i]')).map((tr) => ({
      startSec: Number(tr.querySelector('.dt-s').value) || 0,
      endSec: Number(tr.querySelector('.dt-e').value) || 0,
      label: tr.querySelector('.dt-l').value.trim() || 'Boss 上天',
      kind: tr.querySelector('.dt-k').value,
      clearsTargetDebuffs: tr.querySelector('.dt-c').checked,
    }));

    d.phases = Array.from($('edPhasesBody').querySelectorAll('tr[data-i]')).map((tr) => ({
      startSec: Number(tr.querySelector('.ph-s').value) || 0,
      endSec: Number(tr.querySelector('.ph-e').value) || 0,
      name: tr.querySelector('.ph-n').value.trim() || 'Phase',
      damageWeight: Number(tr.querySelector('.ph-w').value) ?? 1.0,
      clearsTargetDebuffsOnStart: tr.querySelector('.ph-c').checked,
    }));

    d.targetCounts = Array.from($('edTargetsBody').querySelectorAll('tr[data-i]')).map((tr) => ({
      startSec: Number(tr.querySelector('.tc-s').value) || 0,
      targetCount: Math.max(1, Number(tr.querySelector('.tc-c').value) || 1),
    }));

    d.explicitPartyBuffs = Array.from($('edBuffsBody').querySelectorAll('tr[data-i]')).map((tr, idx) => {
      const prev = (d.explicitPartyBuffs || [])[idx] || {};
      return {
        statusId: Number(tr.querySelector('.bf-id').value) || 1878,
        name: tr.querySelector('.bf-n').value.trim() || '团辅',
        startSec: Number(tr.querySelector('.bf-s').value) || 0,
        endSec: Number(tr.querySelector('.bf-e').value) || 0,
        damageMultiplier: Number(tr.querySelector('.bf-m').value) || 1.0,
        critRateBonus: prev.critRateBonus || 0,
        directHitRateBonus: prev.directHitRateBonus || 0,
        isTargetDebuff: prev.isTargetDebuff || false,
      };
    });

    if ((!d.explicitPartyBuffs || d.explicitPartyBuffs.length === 0) && (!d.partyBuffs || d.partyBuffs.length === 0)) {
      d.partyBuffs = [
        { statusId: 1878, name: '占卜', firstApplySec: 7.5, periodSec: 120, durationSec: 20, damageMultiplier: 1.06 },
        { statusId: 1185, name: '义结金兰', firstApplySec: 7.5, periodSec: 120, durationSec: 20, damageMultiplier: 1.05 },
        { statusId: 786, name: '战斗连祷', firstApplySec: 7.5, periodSec: 120, durationSec: 20, critRateBonus: 0.10 },
        { statusId: 141, name: '战斗之声', firstApplySec: 7.5, periodSec: 120, durationSec: 20, directHitRateBonus: 0.20 },
      ];
    }
    return d;
  }

  async function loadTimeline(id) {
    const doc = await api(`/api/timelines/${encodeURIComponent(id)}`);
    state.activeTimelineId = id;
    state.doc = doc;
    if ($('chkAutoSyncLevel').checked) {
      applyLevelPreset(doc.level || 100, true);
    }
    renderKillPills();
    renderEditorFromDoc();
    await runSimulation();
  }

  async function runSimulation() {
    const doc = syncDocFromEditor();
    if (!doc) return;
    $('optBanner').classList.add('hidden');
    const resp = await api('/api/simulate', 'POST', {
      job: state.job,
      mode: 'acr',
      adapterId: state.adapterId,
      stats: readStats(doc.level),
      encounter: {
        preset: 'custom',
        durationSec: Math.round(doc.durationSec),
        customTimeline: doc,
      },
      acr: readAcr(),
    });
    state.lastSim = resp;
    renderSimulation(resp);
  }

  function renderRhythmBar(resp) {
    const durMs = Math.max(1000, resp.report.durationMs);
    const pct = (ms) => ((ms / durMs) * 100).toFixed(3);
    const parts = [];

    for (const ph of resp.phaseWindows || []) {
      parts.push(`<div class="rhythm-phase" style="left:${pct(ph.startMs)}%;width:${pct(ph.endMs - ph.startMs)}%">${esc(ph.label)}</div>`);
    }
    for (const dt of resp.downtimeWindows || []) {
      parts.push(`<div class="rhythm-dt" style="left:${pct(dt.startMs)}%;width:${pct(dt.endMs - dt.startMs)}%" title="${esc(dt.label)} (${(dt.startMs/1000).toFixed(1)}s → ${(dt.endMs/1000).toFixed(1)}s) · 点击编辑"></div>`);
    }
    for (const rw of resp.raidBuffWindows || []) {
      parts.push(`<div class="rhythm-buff" style="left:${pct(rw.startMs)}%;width:${pct(rw.endMs - rw.startMs)}%" title="${esc(rw.label)}"></div>`);
    }
    $('rhythmBar').innerHTML = parts.join('');
  }

  function renderSimulation(resp) {
    const r = resp.report;
    $('contextLine').textContent = `Lv${r.level} · GCD ${(r.gcdMs / 1000).toFixed(2)}s (SkS ${r.skillSpeed}) · 起手 ${$('acrOpener').value} · ${$('acrPotion').checked ? '爆发药开' : '无药'}`;
    $('simTitle').textContent = `${r.driverName} · ${r.encounterName}`;
    $('simSub').textContent = `Lv${r.level} · 总时长 ${fmtMinSec(r.durationMs / 1000)} (${(r.durationMs / 1000).toFixed(1)}s) · 耗时 ${resp.elapsedMs}ms`;

    renderRhythmBar(resp);

    $('kpiRow').innerHTML = [
      ['每秒期望威力 (EP/s)', r.effectivePotencyPerSecond.toFixed(2)],
      ['总期望威力 (EP)', Math.round(r.totalEffectivePotency).toLocaleString()],
      ['团辅内占比', `${r.raidBuffEffectivePotencyShare.toFixed(1)}%`],
      ['GCD 覆盖率', `${r.gcdUptimePercent.toFixed(2)}%`],
      ['累计卡 GCD', `${r.totalClipMs} ms`],
      ['量谱溢出', `${r.gaugeOvercapTotal}`],
      ['GCD / oGCD', `${r.gcdCount} / ${r.ogcdCount}`],
    ].map(([k, v]) => `<div class="kpi"><div class="kpi-label">${k}</div><div class="kpi-val">${v}</div></div>`).join('');

    renderGantt(resp);

    $('diagList').innerHTML = (resp.diagnostics || []).length
      ? resp.diagnostics.map((d) => `
          <div class="diag-row ${d.severity === 'High' ? 'diag-high' : ''}">
            <div>
              <div class="diag-title">${esc(d.summary)}</div>
              <div class="diag-sub">${esc(d.suggestedSourceHint || d.code)}</div>
            </div>
            <div class="diag-loss">-${Math.round(d.estimatedLossPotency)} 威</div>
          </div>`).join('')
      : '<div class="empty">未检测到明显结构性扣分。</div>';

    $('breakdownBody').innerHTML = (r.breakdown || []).map((b) => `
      <tr><td>${esc(b.name)}</td><td class="num">${b.count}</td><td class="num">${Math.round(b.totalRawPotency).toLocaleString()}</td><td class="num">${b.totalEffectivePotency.toFixed(1)}</td><td class="num">${b.sharePercent.toFixed(1)}%</td></tr>`
    ).join('');
  }

  function renderGantt(resp) {
    const r = resp.report;
    const px = state.zoomPxPerSec;
    const minMs = Math.min(0, ...(r.timeline.length ? [r.timeline[0].timeMs] : [0]));
    const offsetSec = Math.max(0, -minMs / 1000) + 1;
    const durSec = Math.max(10, r.durationMs / 1000);
    const width = Math.max(720, Math.ceil((durSec + offsetSec + 3) * px));
    const stage = $('ganttCanvas');
    stage.style.width = `${width}px`;
    stage.style.height = '136px';
    const toX = (ms) => Math.round((ms / 1000 + offsetSec) * px);

    const parts = ['<div class="gantt-ruler">'];
    const step = px >= 40 ? 5 : px >= 20 ? 15 : 30;
    for (let s = 0; s <= Math.ceil(durSec); s += step) {
      const m = Math.floor(s / 60), sec = String(s % 60).padStart(2, '0');
      parts.push(`<div class="tick ${s % 60 === 0 ? 'tick-major' : ''}" style="left:${toX(s * 1000)}px">${m}:${sec}</div>`);
    }
    parts.push('</div>');

    for (const rw of resp.raidBuffWindows || []) {
      const x = toX(rw.startMs), ww = Math.max(2, toX(rw.endMs) - x);
      parts.push(`<div class="band band-raid" style="left:${x}px;width:${ww}px"><span>${esc(rw.label)}</span></div>`);
    }
    for (const dt of resp.downtimeWindows || []) {
      const x = toX(dt.startMs), ww = Math.max(2, toX(dt.endMs) - x);
      parts.push(`<div class="band band-dt" style="left:${x}px;width:${ww}px"><span>${esc(dt.label)}</span></div>`);
    }
    for (const ph of resp.phaseWindows || []) {
      const x = toX(ph.startMs), ww = Math.max(2, toX(ph.endMs) - x);
      parts.push(`<div class="phase-band" style="left:${x}px;width:${ww}px" title="${esc(ph.label)}">${esc(ph.label)}</div>`);
    }

    const gcdW = Math.max(20, Math.round((r.gcdMs / 1000) * px) - 2);
    const ogcdW = Math.max(16, Math.round(0.65 * px) - 1);
    for (let i = 0; i < r.timeline.length; i++) {
      const c = r.timeline[i];
      const cls = c.isItem ? 'cast-item' : c.isGcd ? (c.guaranteedCritDh ? 'cast-burst' : 'cast-gcd') : 'cast-ogcd';
      const w = c.isGcd ? gcdW : (c.isItem ? Math.max(ogcdW, Math.round(1.3 * px)) : ogcdW);
      parts.push(`<div class="cast-block ${cls}${c.clipMs > 0 ? ' cast-clip' : ''}" data-idx="${i}" style="left:${toX(c.timeMs)}px;width:${w}px">${esc(c.name)}</div>`);
    }

    stage.innerHTML = parts.join('');
    stage._tl = r.timeline;
  }

  function bindTooltip() {
    const tip = $('tooltip');
    $('ganttCanvas').addEventListener('mousemove', (e) => {
      const blk = e.target.closest('.cast-block');
      if (!blk || !$('ganttCanvas')._tl) { tip.classList.add('hidden'); return; }
      const c = $('ganttCanvas')._tl[Number(blk.dataset.idx)];
      if (!c) return;
      tip.innerHTML = `
        <div class="tt-title">${esc(c.name)}</div>
        <div class="tt-row"><span>时间</span><span>${(c.timeMs / 1000).toFixed(2)}s</span></div>
        <div class="tt-row"><span>裸威 / 期望EP</span><span>${Math.round(c.rawPotency)} / ${c.effectivePotency.toFixed(1)}</span></div>
        <div class="tt-row"><span>量谱 / 目标 / Clip</span><span>${c.gaugeAfter} / ${c.targetCount}目标 / ${c.clipMs}ms</span></div>
        <div class="tt-buffs">快照 Buff: ${esc(c.activeBuffSummary || '-')}</div>`;
      tip.classList.remove('hidden');
      tip.style.left = `${Math.min(window.innerWidth - 310, e.clientX + 14)}px`;
      tip.style.top = `${Math.min(window.innerHeight - 150, e.clientY + 14)}px`;
    });
    $('ganttCanvas').addEventListener('mouseleave', () => tip.classList.add('hidden'));
  }

  async function refreshAll(preferredId = null) {
    const meta = await api(`/api/meta?job=${encodeURIComponent(state.job)}`);
    state.adapters = meta.adapters || [];
    const eligible = state.adapters.filter((a) => (a.supportedJobs || []).some((j) => j.toUpperCase() === state.job));
    $('adapterSelect').innerHTML = eligible.map((a) => `<option value="${esc(a.adapterId)}">[${a.isExternal ? '外部' : '内置'}] ${esc(a.displayName)}</option>`).join('');
    if (!state.adapterId || !eligible.some((a) => a.adapterId === state.adapterId)) {
      state.adapterId = eligible[0]?.adapterId || null;
    }
    if (state.adapterId) $('adapterSelect').value = state.adapterId;

    state.timelines = await api('/api/timelines');
    renderDutyStrip();
    renderKillPills();

    const targetId = preferredId
      || state.timelines.find((t) => getDutyOfTimeline(t) === state.activeDuty)?.id
      || state.timelines[0]?.id;
    if (targetId) await loadTimeline(targetId);
  }

  async function init() {
    bindTooltip();

    $('jobSelect').addEventListener('change', async () => {
      state.job = $('jobSelect').value;
      await refreshAll(state.activeTimelineId);
    });
    $('adapterSelect').addEventListener('change', async () => {
      state.adapterId = $('adapterSelect').value;
      await runSimulation();
    });
    $('btnReloadAdapters').addEventListener('click', async () => {
      await api(`/api/adapters/reload?job=${encodeURIComponent(state.job)}`, 'POST');
      await refreshAll(state.activeTimelineId);
      showToast('已重载外部 ACR 插件');
    });

    $('dutyStrip').addEventListener('click', async (e) => {
      const pill = e.target.closest('.duty-pill');
      if (!pill) return;
      state.activeDuty = pill.dataset.duty;
      $('batchSection').classList.add('hidden');
      renderDutyStrip();
      renderKillPills();
      const first = state.timelines.filter((t) => getDutyOfTimeline(t) === state.activeDuty).sort((a, b) => a.durationSec - b.durationSec)[0];
      if (first) await loadTimeline(first.id);
    });

    $('killPills').addEventListener('click', async (e) => {
      const pill = e.target.closest('.kill-pill');
      if (pill) await loadTimeline(pill.dataset.id);
    });

    document.querySelectorAll('.dur-nudge').forEach((btn) => btn.addEventListener('click', async () => {
      const next = Math.max(15, (Number($('quickDurInput').value) || 480) + Number(btn.dataset.delta));
      $('quickDurInput').value = next;
      $('edDuration').value = next;
      await runSimulation();
    }));
    $('btnRerunQuick').addEventListener('click', async () => {
      $('edDuration').value = Math.max(15, Number($('quickDurInput').value) || 480);
      await runSimulation();
    });

    $('rhythmBar').addEventListener('click', (e) => {
      if (e.target.closest('.rhythm-dt')) {
        switchDrawerTab('dt');
        openDrawer('timelineDrawer');
      }
    });

    $('btnOpenTimelineDrawer').addEventListener('click', () => openDrawer('timelineDrawer'));
    $('btnOpenStatsDrawer').addEventListener('click', () => openDrawer('statsDrawer'));
    $('btnCloseTimelineDrawer').addEventListener('click', closeDrawers);
    $('btnCloseStatsDrawer').addEventListener('click', closeDrawers);
    $('drawerBackdrop').addEventListener('click', closeDrawers);
    document.querySelectorAll('.d-tab').forEach((b) => b.addEventListener('click', () => switchDrawerTab(b.dataset.dtab)));

    $('btnNewCustom').addEventListener('click', () => {
      state.activeDuty = 'custom';
      state.activeTimelineId = null;
      state.doc = {
        schemaVersion: '1.0',
        id: `custom_${Date.now().toString().slice(-6)}`,
        name: '新建自定义副本',
        source: 'Custom Editor',
        level: 100,
        dutyKey: 'custom',
        dutyName: '自定义副本',
        category: 'Custom',
        durationSec: 480,
        delayPeriodicPartyBuffsAcrossDowntime: true,
        periodicBuffDelayAfterDowntimeSec: 2.5,
        downtimes: [{ startSec: 150, endSec: 170, label: 'P1→P2 上天', kind: 'Untargetable', clearsTargetDebuffs: true }],
        phases: [
          { startSec: 0, endSec: 150, name: 'P1', damageWeight: 1.0, clearsTargetDebuffsOnStart: false },
          { startSec: 170, endSec: 480, name: 'P2', damageWeight: 1.0, clearsTargetDebuffsOnStart: true },
        ],
        targetCounts: [{ startSec: 0, targetCount: 1 }],
        partyBuffs: [],
        explicitPartyBuffs: [],
      };
      renderDutyStrip();
      renderKillPills();
      renderEditorFromDoc();
      switchDrawerTab('dt');
      openDrawer('timelineDrawer');
    });

    document.querySelectorAll('.lv-preset').forEach((btn) => btn.addEventListener('click', () => {
      const lv = Number(btn.dataset.lv);
      $('edLevel').value = String(lv);
      applyLevelPreset(lv, true);
    }));
    $('edLevel').addEventListener('change', () => {
      const lv = Number($('edLevel').value) || 100;
      $('edBadge').textContent = `Lv${lv}`;
      if ($('chkAutoSyncLevel').checked) applyLevelPreset(lv, true);
    });

    $('btnAddDowntime').addEventListener('click', () => {
      syncDocFromEditor();
      state.doc.downtimes.push({ startSec: 120, endSec: 135, label: '新增上天', kind: 'Untargetable', clearsTargetDebuffs: true });
      renderEditorFromDoc();
    });
    $('btnAddPhase').addEventListener('click', () => {
      syncDocFromEditor();
      state.doc.phases.push({ startSec: 0, endSec: state.doc.durationSec, name: `P${state.doc.phases.length + 1}`, damageWeight: 1.0, clearsTargetDebuffsOnStart: true });
      renderEditorFromDoc();
    });
    $('btnAutoPhases').addEventListener('click', () => {
      const d = syncDocFromEditor();
      const dts = [...(d.downtimes || [])].sort((a, b) => a.startSec - b.startSec);
      const phases = [];
      let cur = 0; let idx = 1;
      for (const dt of dts) {
        if (dt.startSec > cur + 0.5) {
          phases.push({ startSec: cur, endSec: dt.startSec, name: `P${idx}`, damageWeight: 1.0, clearsTargetDebuffsOnStart: idx > 1 });
          idx++;
        }
        cur = Math.max(cur, dt.endSec);
      }
      if (d.durationSec > cur + 0.5) {
        phases.push({ startSec: cur, endSec: d.durationSec, name: `P${idx}`, damageWeight: 1.0, clearsTargetDebuffsOnStart: idx > 1 });
      }
      d.phases = phases;
      renderEditorFromDoc();
    });
    $('btnAddTarget').addEventListener('click', () => {
      syncDocFromEditor();
      state.doc.targetCounts.push({ startSec: 200, targetCount: 2 });
      renderEditorFromDoc();
    });
    $('btnAddBuff').addEventListener('click', () => {
      syncDocFromEditor();
      state.doc.explicitPartyBuffs.push({ statusId: 1878, name: '占卜', startSec: 7.5, endSec: 27.5, damageMultiplier: 1.06 });
      renderEditorFromDoc();
    });
    $('btnClearExplicitBuffs').addEventListener('click', () => {
      syncDocFromEditor();
      state.doc.explicitPartyBuffs = [];
      renderEditorFromDoc();
      showToast('已改用 2m 周期团辅');
    });

    $('edDowntimesBody').addEventListener('click', (e) => {
      const b = e.target.closest('.del-dt'); if (!b) return;
      syncDocFromEditor(); state.doc.downtimes.splice(Number(b.dataset.i), 1); renderEditorFromDoc();
    });
    $('edPhasesBody').addEventListener('click', (e) => {
      const b = e.target.closest('.del-ph'); if (!b) return;
      syncDocFromEditor(); state.doc.phases.splice(Number(b.dataset.i), 1); renderEditorFromDoc();
    });
    $('edTargetsBody').addEventListener('click', (e) => {
      const b = e.target.closest('.del-tc'); if (!b) return;
      syncDocFromEditor(); state.doc.targetCounts.splice(Number(b.dataset.i), 1); renderEditorFromDoc();
    });
    $('edBuffsBody').addEventListener('click', (e) => {
      const b = e.target.closest('.del-bf'); if (!b) return;
      syncDocFromEditor(); state.doc.explicitPartyBuffs.splice(Number(b.dataset.i), 1); renderEditorFromDoc();
    });

    $('btnApplyTimeline').addEventListener('click', async () => {
      $('quickDurInput').value = Math.round(Number($('edDuration').value) || 480);
      await runSimulation();
      closeDrawers();
    });
    $('btnApplyStats').addEventListener('click', async () => {
      await runSimulation();
      closeDrawers();
    });

    $('btnSaveTimeline').addEventListener('click', async () => {
      const doc = syncDocFromEditor();
      if (!doc) return;
      const resp = await api('/api/timelines/save', 'POST', { document: doc, saveAsId: doc.id });
      state.activeDuty = getDutyOfTimeline(resp.summary);
      state.activeTimelineId = resp.savedId;
      await refreshAll(resp.savedId);
      closeDrawers();
      showToast(`已保存时间轴：${resp.savedId}`);
    });

    $('btnDeleteTimeline').addEventListener('click', async () => {
      const id = $('edId').value.trim();
      if (!id || !window.confirm(`确定删除时间轴 ${id} 吗？`)) return;
      await api(`/api/timelines/${encodeURIComponent(id)}`, 'DELETE');
      state.activeTimelineId = null;
      closeDrawers();
      await refreshAll();
      showToast(`已删除 ${id}`);
    });

    $('btnOptimizeQuick').addEventListener('click', async () => {
      const doc = syncDocFromEditor();
      if (!doc) return;
      const dur = Math.min(1200, Math.round(doc.durationSec));
      const bw = dur > 480 ? 32 : 48;
      showToast(`正在运行全轴 Beam Search 寻优（${dur}s, beam=${bw}）...`);
      const opt = await api('/api/optimize', 'POST', {
        job: state.job,
        adapterId: state.adapterId,
        stats: readStats(doc.level),
        encounter: { preset: 'custom', durationSec: dur, customTimeline: doc },
        beamWidth: bw,
        enablePotion: $('acrPotion').checked,
      });
      state.lastSim = opt.optimal;
      renderSimulation(opt.optimal);
      const b = $('optBanner');
      b.className = 'banner';
      b.textContent = `Beam Search (${opt.evaluatedStates} 状态, ${opt.searchElapsedMs}ms)：理论最优 ${opt.optimal.report.effectivePotencyPerSecond.toFixed(2)} EP/s vs ACR ${opt.acrBaseline.report.effectivePotencyPerSecond.toFixed(2)} EP/s (${opt.acrVsOptimalPct.toFixed(1)}%)`;
      b.classList.remove('hidden');
    });

    $('btnBatchCompare').addEventListener('click', async () => {
      const ids = state.timelines.filter((t) => getDutyOfTimeline(t) === state.activeDuty).map((t) => t.id);
      if (ids.length === 0) { showToast('当前分类没有可对比的时间轴'); return; }
      const resp = await api('/api/simulate/batch', 'POST', {
        job: state.job,
        adapterId: state.adapterId,
        stats: readStats(Number($('edLevel').value) || 100),
        acr: readAcr(),
        timelineIds: ids,
        autoSyncLevel: $('chkAutoSyncLevel').checked,
      });
      $('batchSection').classList.remove('hidden');
      $('batchTitle').textContent = `同副本击杀时间对比 (${resp.job}, ${resp.rows.length} 份, ${resp.elapsedMs}ms)`;
      $('batchBody').innerHTML = resp.rows
        .sort((a, b) => a.durationSec - b.durationSec)
        .map((r) => `
          <tr class="batch-row" data-id="${esc(r.timelineId)}" style="cursor:pointer">
            <td><strong>${esc(r.name)}</strong></td>
            <td class="num">Lv${r.level}</td>
            <td class="num">${fmtMinSec(r.durationSec)}</td>
            <td class="num">${r.uptimePct.toFixed(1)}%</td>
            <td class="num">${r.downtimeCount}</td>
            <td class="num"><strong>${r.effectivePotencyPerSecond.toFixed(2)}</strong></td>
            <td class="num">${Math.round(r.totalEffectivePotency).toLocaleString()}</td>
            <td class="num">${r.raidBuffSharePct.toFixed(1)}%</td>
            <td class="num">${r.gcdUptimePct.toFixed(1)}%</td>
            <td class="num">${r.totalClipMs}ms</td>
          </tr>`).join('');
    });

    $('btnCloseBatch').addEventListener('click', () => $('batchSection').classList.add('hidden'));
    $('batchBody').addEventListener('click', async (e) => {
      const tr = e.target.closest('.batch-row');
      if (tr) await loadTimeline(tr.dataset.id);
    });

    $('impFormat').addEventListener('change', () => {
      const isFflogs = $('impFormat').value === 'fflogs';
      $('impReport').parentElement.classList.toggle('hidden', !isFflogs);
      $('impFight').parentElement.classList.toggle('hidden', !isFflogs);
      $('impContent').classList.toggle('hidden', isFflogs);
    });
    $('btnDoImport').addEventListener('click', async () => {
      const fmt = $('impFormat').value;
      const resp = await api('/api/timelines/import', 'POST', {
        format: fmt,
        content: $('impContent').value,
        reportCode: $('impReport').value || null,
        fightId: $('impFight').value ? Number($('impFight').value) : null,
        saveAsId: $('impId').value || null,
      });
      state.activeDuty = getDutyOfTimeline(resp.summary);
      await refreshAll(resp.savedId);
      closeDrawers();
      showToast(`已导入：${resp.savedId}`);
    });

    $('zoomSlider').addEventListener('input', (e) => {
      state.zoomPxPerSec = Number(e.target.value);
      if (state.lastSim) renderGantt(state.lastSim);
    });

    await refreshAll();
  }

  init().catch((err) => showToast(`初始化失败: ${err.message}`, 5000));
})();
