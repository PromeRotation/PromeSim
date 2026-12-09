(() => {
  const ALL_JOBS = [
    'WAR', 'DRK', 'PLD', 'GNB',
    'WHM', 'SCH', 'AST', 'SGE',
    'MNK', 'DRG', 'NIN', 'SAM', 'RPR', 'VPR',
    'BRD', 'MCH', 'DNC',
    'BLM', 'SMN', 'RDM', 'PCT',
  ];

  const state = {
    timelines: [],
    skills: [],
    catalog: null,
    selectedDutyKey: '',
    selectedId: '',
    partyJobs: [],
    defaultPartyJobs: [],
    squishyMaxHp: null,
    tankMaxHp: null,
    safetyMarginPct: 0.15,
    enableEarlyCastLookahead: true,
    lockedCasts: [],
    tankbusterOverrides: {},
    selectedClusterId: null,
    solveData: null, // { plan, downtimes, phases }
    lineFilter: 'All',
    highRawOnly: false,
    warnOnly: false,
    partialOnly: false,
    searchText: '',
    windowStart: 0,
    windowEnd: 180,
    selectedCastId: null,
    exportFmt: 'markdown',
    skillsFilter: 'Party',
  };

  const $ = (id) => document.getElementById(id);

  const TB_STRATEGIES = [
    ['Auto', '自动'],
    ['MtInvuln', 'MT无敌'],
    ['StInvuln', 'ST无敌'],
    ['SwapMtFirst', '换T(MT→ST)'],
    ['SwapStFirst', '换T(ST→MT)'],
    ['MtMit', 'MT硬吃'],
    ['StMit', 'ST硬吃'],
    ['BothMit', '双T同吃'],
    ['BothInvuln', '双T无敌'],
  ];

  function tbStratLabel(key) {
    const found = TB_STRATEGIES.find(([k]) => k === key);
    return found ? found[1] : (key || '自动');
  }

  function esc(str) {
    return String(str ?? '')
      .replace(/&/g, '&amp;')
      .replace(/</g, '&lt;')
      .replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;');
  }

  function showToast(msg, isError = false) {
    const el = $('toast');
    el.textContent = msg;
    el.className = isError ? 'toast error' : 'toast';
    el.classList.remove('hidden');
    clearTimeout(showToast._timer);
    showToast._timer = setTimeout(() => el.classList.add('hidden'), 3600);
  }

  async function apiJson(url, opts = {}) {
    const res = await fetch(url, {
      headers: { 'Content-Type': 'application/json' },
      ...opts,
    });
    const data = await res.json().catch(() => ({}));
    if (!res.ok) throw new Error(data.error || `HTTP ${res.status}`);
    return data;
  }

  function fmtNum(n) {
    return Number(n || 0).toLocaleString('en-US');
  }

  function fmtTime(sec) {
    const s = Math.max(0, Number(sec || 0));
    const m = Math.floor(s / 60);
    const r = (s - m * 60).toFixed(1).padStart(4, '0');
    return `${m}:${r}`;
  }

  function roleForJob(job) {
    if (['WAR', 'DRK', 'PLD', 'GNB'].includes(job)) return 'Tank';
    if (['WHM', 'SCH', 'AST', 'SGE'].includes(job)) return 'Healer';
    if (['MNK', 'DRG', 'NIN', 'SAM', 'RPR', 'VPR'].includes(job)) return 'Melee';
    if (['BRD', 'MCH', 'DNC'].includes(job)) return 'Ranged';
    return 'Caster';
  }

  function getActiveTimelineMeta() {
    return state.timelines.find((t) => t.id === state.selectedId) || null;
  }

  async function bootstrap() {
    try {
      const [timelines, skills, catalog] = await Promise.all([
        apiJson('/api/mitigation/timelines'),
        apiJson('/api/mitigation/skills'),
        apiJson('/api/mitigation/catalog').catch(() => ({ duties: [] })),
      ]);
      state.timelines = timelines || [];
      state.skills = skills || [];
      state.catalog = catalog || { duties: [] };

      if (state.timelines.length === 0) {
        $('contextLine').textContent = '未检测到 Boss 伤害轴，请点击右上角「导入 FFLogs」。';
        renderDutyAndLogStrips();
        return;
      }

      const dmuDuty = (state.catalog.duties || []).find((d) => d.dutyKey === 'dmu');
      const initId = dmuDuty?.recommendedLogId || state.timelines.find((t) => t.id.startsWith('dmu'))?.id || state.timelines[0].id;
      selectTimeline(initId);
      await solveCurrent();
    } catch (err) {
      showToast(`初始化失败: ${err.message}`, true);
    }
  }

  function selectTimeline(id) {
    state.selectedId = id;
    const meta = getActiveTimelineMeta();
    state.selectedDutyKey = (meta?.dutyKey || id.split('_')[0] || 'custom').toLowerCase();
    state.defaultPartyJobs = meta?.partyJobs?.length ? [...meta.partyJobs] : ['WAR', 'DRK', 'AST', 'SCH', 'SAM', 'RPR', 'BRD', 'PCT'];
    state.partyJobs = [...state.defaultPartyJobs];
    state.squishyMaxHp = null;
    state.tankMaxHp = null;
    state.lockedCasts = [];
    state.tankbusterOverrides = {};
    state.selectedClusterId = null;
    state.selectedCastId = null;

    const dur = meta?.durationSec || 180;
    state.windowStart = 0;
    state.windowEnd = Math.min(dur, 180);
    renderDutyAndLogStrips();
    renderCatalogTable();
  }

  async function solveCurrent() {
    if (!state.selectedId) return;
    $('btnResolve').disabled = true;
    try {
      const payload = {
        damageTimelineId: state.selectedId,
        partyJobs: state.partyJobs,
        squishyMaxHp: state.squishyMaxHp,
        tankMaxHp: state.tankMaxHp,
        safetyMarginPct: state.safetyMarginPct,
        includeRaidwides: true,
        includeTankbusters: true,
        enableEarlyCastLookahead: state.enableEarlyCastLookahead,
        lockedCasts: state.lockedCasts.map((l) => ({
          skillKey: l.skillKey,
          memberLabel: l.memberLabel,
          castSec: Number(l.castSec),
        })),
        tankbusterOverrides: Object.entries(state.tankbusterOverrides).map(([cid, strategy]) => ({
          clusterId: Number(cid),
          strategy,
        })),
      };
      const data = await apiJson('/api/mitigation/solve', {
        method: 'POST',
        body: JSON.stringify(payload),
      });
      state.solveData = data;
      const sum = data.plan.summary;
      state.squishyMaxHp = sum.squishyMaxHp;
      state.tankMaxHp = sum.tankMaxHp;

      renderContext();
      renderKpis();
      renderPinnedStrip();
      renderWindowBar();
      renderGantt();
      renderWaveTable();
      renderInspector();
      renderTbClusterBar();
      renderLockedList();
    } catch (err) {
      showToast(`求解失败: ${err.message}`, true);
    } finally {
      $('btnResolve').disabled = false;
    }
  }

  function renderDutyAndLogStrips() {
    const dutyEl = $('dutyStrip');
    const logEl = $('logStrip');
    if (state.timelines.length === 0) {
      dutyEl.innerHTML = '<span class="sub">暂无本地 Boss 伤害时间轴</span>';
      logEl.innerHTML = '';
      return;
    }

    const duties = state.catalog?.duties || [];
    if (duties.length === 0) {
      dutyEl.innerHTML = state.timelines.map((t) => `
        <button type="button" class="dmg-pill ${t.id === state.selectedId ? 'active' : ''}" data-id="${esc(t.id)}">
          <span>${esc(t.dutyName || t.name || t.id)}</span>
          <span class="lv-tag">Lv${t.level}</span>
        </button>
      `).join('');
      logEl.innerHTML = '';
      return;
    }

    dutyEl.innerHTML = duties.map((d) => `
      <button type="button" class="dmg-pill ${d.dutyKey === state.selectedDutyKey ? 'active' : ''}" data-duty="${esc(d.dutyKey)}">
        <span>${esc(d.dutyName || d.dutyKey.toUpperCase())}</span>
        <span class="lv-tag">Lv${d.level} · ${d.totalUniqueSkills}技</span>
      </button>
    `).join('');

    const curDuty = duties.find((d) => d.dutyKey === state.selectedDutyKey) || duties[0];
    const logs = state.timelines
      .filter((t) => (t.dutyKey || t.id.split('_')[0] || '').toLowerCase() === curDuty.dutyKey)
      .sort((a, b) => a.durationSec - b.durationSec);

    const pills = logs.map((t) => {
      const isRec = curDuty.recommendedLogId === t.id;
      return `<button type="button" class="log-pill ${t.id === state.selectedId ? 'active' : ''}" data-id="${esc(t.id)}">
        ${fmtTime(t.durationSec)} (${t.eventCount}波)${isRec ? ' ★最全' : ''}
      </button>`;
    }).join('');

    const missing = curDuty.missingSkillsByLog?.[state.selectedId] || [];
    const missHtml = missing.length > 0
      ? `<button type="button" id="btnJumpMissing" class="missing-chip" title="${esc(missing.join(', '))}">⚠ 本日志缺 ${missing.length} 个部分/RNG机制（点此看全技能图鉴）</button>`
      : `<span class="sub" style="margin-left:6px;color:#86efac">✓ 本日志覆盖该绝本全部常见技能</span>`;

    logEl.innerHTML = `<span class="sub" style="margin-right:4px">通关日志(${logs.length}):</span>${pills}${missHtml}`;
  }

  function renderCatalogTable() {
    const duties = state.catalog?.duties || [];
    const curDuty = duties.find((d) => d.dutyKey === state.selectedDutyKey);
    if (!curDuty) {
      $('catalogSummaryLine').textContent = '暂无跨日志汇总数据';
      $('catalogTableBody').innerHTML = '';
      return;
    }

    $('catalogSummaryLine').textContent =
      `${curDuty.dutyName} (Lv${curDuty.level}) · 已汇总 ${curDuty.logCount} 份日志 · 共 ${curDuty.totalUniqueSkills} 个技能（必出 ${curDuty.guaranteedSkillsCount} / 部分或RNG ${curDuty.PartialOrRngSkillsCount ?? curDuty.partialOrRngSkillsCount}）`;

    const q = state.searchText.trim().toLowerCase();
    const rows = (curDuty.skills || []).filter((s) => {
      if (state.partialOnly && !s.isPartialCoverage) return false;
      if (q && !`${s.abilityName} ${s.abilityId} ${s.damageType} ${s.category}`.toLowerCase().includes(q)) return false;
      return true;
    });

    $('catalogTableBody').innerHTML = rows.map((s) => {
      const covCls = s.isPartialCoverage ? 'st-Warning' : 'st-Safe';
      const covTxt = s.isPartialCoverage ? `${s.seenInLogsCount}/${s.totalLogsCount} (RNG/部分)` : `${s.seenInLogsCount}/${s.totalLogsCount}`;
      const ntText = s.nonTankRawMax > 0 ? `${fmtNum(s.nonTankRawMedian)} / ${fmtNum(s.nonTankRawMax)}` : '-';
      const tkText = s.tankRawMax > 0 ? `${fmtNum(s.tankRawMedian)} / ${fmtNum(s.tankRawMax)}` : '-';
      return `<tr>
        <td style="font-family:var(--mono)">${s.earliestSec.toFixed(1)}s</td>
        <td><strong>${esc(s.abilityName)}</strong> <span class="sub">(${s.abilityId})</span></td>
        <td>${esc(s.damageType)}</td>
        <td>${esc(s.category)}</td>
        <td><span class="status-pill ${covCls}">${covTxt}</span></td>
        <td class="num" style="font-family:var(--mono)">${ntText}</td>
        <td class="num" style="font-family:var(--mono)">${tkText}</td>
        <td class="num" style="font-family:var(--mono)">${s.observedMultMedian.toFixed(2)}</td>
        <td style="font-size:11px;color:var(--muted)">${esc((s.logIds || []).join(', '))}</td>
      </tr>`;
    }).join('');
  }

  function renderContext() {
    const sum = state.solveData?.plan?.summary;
    if (!sum) return;
    $('contextLine').textContent =
      `${sum.timelineName} (Lv${sum.level}, ${sum.durationSec.toFixed(1)}s) · 阵容: ${sum.partySlots.join(' / ')} · 血量 非坦 ${fmtNum(sum.squishyMaxHp)} / 坦 ${fmtNum(sum.tankMaxHp)}`;
  }

  function renderKpis() {
    const sum = state.solveData?.plan?.summary;
    if (!sum) return;
    const totalLethal = sum.raidLethalCount + sum.tankLethalCount;
    const card = $('kpiSurvivalCard');
    card.style.borderColor = totalLethal === 0 ? 'rgba(34,197,94,0.55)' : 'rgba(239,68,68,0.7)';
    $('kpiSurvival').textContent = totalLethal === 0 ? '0 致死 ✓' : `${totalLethal} 致死 !`;
    $('kpiSurvival').style.color = totalLethal === 0 ? '#86efac' : '#fca5a5';
    $('kpiSurvivalSub').textContent =
      `全团 安全${sum.raidSafeCount}/警${sum.raidWarningCount}/死${sum.raidLethalCount} · 死刑 安全${sum.tankSafeCount}/警${sum.tankWarningCount}/死${sum.tankLethalCount}`;

    $('kpiGcdTax').textContent = `${sum.healerGcdTaxCount.toFixed(1)} GCD`;
    $('kpiCastTotal').textContent = `总排轴技能 ${sum.totalScheduledCasts} 个 (机制特判 ${sum.scriptedMechanicCount})`;

    $('kpiHighlights').textContent = `提前 ${sum.earlyCastCount} · 多波 ${sum.multiWaveDoubleDipCount}`;
    $('kpiHighlightsSub').textContent = '自动提前转 CD & 一技多波覆盖';

    $('kpiCoop').textContent = `${state.lockedCasts.length} 已锁定`;
    $('kpiElapsed').textContent = `求解耗时 ${sum.elapsedMs.toFixed(1)} ms`;
  }

  function renderWindowBar() {
    const sum = state.solveData?.plan?.summary;
    if (!sum) return;
    const dur = Math.ceil(sum.durationSec);
    const pills = [{ label: `全览 (0~${dur}s)`, start: 0, end: dur }];
    for (let s = 0; s < dur; s += 180) {
      const e = Math.min(dur, s + 180);
      pills.push({ label: `${Math.round(s / 60)}~${(e / 60).toFixed(1).replace(/\.0$/, '')}m (${s}~${e}s)`, start: s, end: e });
    }
    $('windowBar').innerHTML = '<span class="sub" style="margin-right:4px">时间段:</span>' +
      pills.map((p) => {
        const active = Math.abs(state.windowStart - p.start) < 0.5 && Math.abs(state.windowEnd - p.end) < 0.5;
        return `<button type="button" class="win-pill ${active ? 'active' : ''}" data-start="${p.start}" data-end="${p.end}">${esc(p.label)}</button>`;
      }).join('');
  }

  function filteredCheckpoints() {
    const cps = state.solveData?.plan?.checkpoints || [];
    const q = state.searchText.trim().toLowerCase();
    return cps.filter((c) => {
      if (state.lineFilter !== 'All' && c.line !== state.lineFilter) return false;
      if (state.highRawOnly && c.rawDamage < 180000) return false;
      if (state.warnOnly && c.status !== 'Warning' && c.status !== 'Lethal') return false;
      if (q) {
        const hay = `${c.label} ${c.activeMitigations.join(' ')} ${c.healingUsed.join(' ')}`.toLowerCase();
        if (!hay.includes(q)) return false;
      }
      return true;
    });
  }

  function renderGantt() {
    const data = state.solveData;
    if (!data) return;
    const { plan, downtimes } = data;
    const wStart = state.windowStart;
    const wSpan = Math.max(10, state.windowEnd - state.windowStart);
    const pct = (sec) => ((sec - wStart) / wSpan) * 100;

    // 1. Axis ticks
    const step = wSpan <= 200 ? 15 : (wSpan <= 450 ? 30 : 60);
    const ticks = [];
    for (let t = Math.ceil(wStart / step) * step; t <= state.windowEnd; t += step) {
      const left = pct(t);
      if (left >= 0 && left <= 99) {
        ticks.push(`<div class="gantt-tick" style="left:${left.toFixed(2)}%">${t}s</div>`);
      }
    }
    $('ganttAxis').innerHTML = ticks.join('');

    // 2. Boss Track (Downtimes + Wave bars)
    const dtHtml = (downtimes || []).map((dt) => {
      const s = Math.max(wStart, dt.startSec);
      const e = Math.min(state.windowEnd, dt.endSec);
      if (e <= s) return '';
      const l = pct(s);
      const w = Math.max(0.5, pct(e) - l);
      return `<div class="dt-band" style="left:${l.toFixed(2)}%;width:${w.toFixed(2)}%" title="${esc(dt.label)} (${dt.startSec.toFixed(1)}s~${dt.endSec.toFixed(1)}s)">${esc(dt.label)}</div>`;
    }).join('');

    const cps = filteredCheckpoints().filter((c) => c.snapshotSec >= wStart && c.snapshotSec <= state.windowEnd);
    const maxRaw = Math.max(250000, ...cps.filter((c) => !c.isScriptedMechanic).map((c) => c.rawDamage));
    const waveHtml = cps.map((c) => {
      const l = Math.min(99.5, Math.max(0, pct(c.snapshotSec)));
      const h = c.isScriptedMechanic ? 24 : Math.max(16, Math.min(100, Math.round((c.rawDamage / maxRaw) * 100)));
      const vulnTip = c.isVulnViolation ? ` · ☠ ${c.vulnNote}` : (c.inflictsTankVuln ? ` · ⚠ 附带${c.tankVulnName || '易伤'}(${c.tankVulnDurationSec}s)` : '');
      const tip = `${c.snapshotSec.toFixed(1)}s ${c.label} (${fmtNum(c.rawDamage)})${vulnTip}`;
      return `<div class="wave-bar wave-${esc(c.status)}" style="left:${l.toFixed(2)}%;height:${h}%" data-cp-idx="${c.index}" data-cp-line="${esc(c.line)}" title="${esc(tip)}"></div>`;
    }).join('');
    $('bossTrack').innerHTML = dtHtml + waveHtml;

    // 3. 8 Swimlanes
    const slots = plan.summary.partySlots || [];
    const q = state.searchText.trim().toLowerCase();
    const casts = (plan.casts || []).filter((c) => {
      if (c.effectiveEndSec < wStart || c.castSec > state.windowEnd) return false;
      if (q) {
        const hay = `${c.skillName} ${c.memberLabel} ${c.reason} ${c.coveredMechanics.join(' ')}`.toLowerCase();
        if (!hay.includes(q)) return false;
      }
      return true;
    });

    $('swimlanesContainer').innerHTML = slots.map((slotLabel) => {
      const m = slotLabel.match(/\(([^)]+)\)/);
      const job = m ? m[1] : 'WAR';
      const role = roleForJob(job);
      const laneCasts = casts.filter((c) => c.memberLabel === slotLabel);

      const pillsHtml = laneCasts.map((c) => {
        const s = Math.max(wStart, c.castSec);
        const e = Math.min(state.windowEnd, Math.max(c.castSec + 1.5, c.effectiveEndSec));
        const l = pct(s);
        const w = Math.max(1.6, pct(e) - l);
        const cls = [
          'cast-pill',
          `cast-${role}`,
          c.gcdTax > 0 ? 'cast-gcd' : '',
          c.isLocked ? 'locked' : '',
          c.castId === state.selectedCastId ? 'selected' : '',
        ].filter(Boolean).join(' ');

        const badges = [];
        if (c.isLocked) badges.push('<span class="badge-mini">锁</span>');
        if (c.isEarlyCast) badges.push('<span class="badge-mini">早</span>');
        if (c.coveredCheckpointCount >= 2) badges.push(`<span class="badge-mini">x${c.coveredCheckpointCount}</span>`);

        return `<div class="${cls}" style="left:${l.toFixed(2)}%;width:${w.toFixed(2)}%" data-cast-id="${esc(c.castId)}" title="${esc(c.castSec.toFixed(1) + 's ' + c.skillName + ' · ' + c.reason)}">
          <span>${esc(c.skillName)}</span>${badges.join('')}
        </div>`;
      }).join('');

      return `<div class="swimlane-row">
        <div class="lane-label"><span class="role-dot role-${role}"></span>${esc(slotLabel)}</div>
        <div class="swimlane-track" data-member="${esc(slotLabel)}">${pillsHtml}</div>
      </div>`;
    }).join('');
  }

  function renderInspector() {
    const box = $('castInspector');
    const casts = state.solveData?.plan?.casts || [];
    const cast = casts.find((c) => c.castId === state.selectedCastId);
    if (!cast) {
      box.classList.add('hidden');
      return;
    }
    box.classList.remove('hidden');
    $('inspTitle').textContent = `${cast.memberLabel} · ${cast.skillName} (${cast.castSec.toFixed(1)}s)`;
    $('inspMeta').textContent =
      `生效 ${cast.effectiveStartSec.toFixed(1)}s ~ ${cast.effectiveEndSec.toFixed(1)}s · CD ${cast.cooldownSec}s · 覆盖 ${cast.coveredCheckpointCount} 波${cast.coveredMechanics.length ? ' (' + cast.coveredMechanics.slice(0, 3).join(', ') + ')' : ''}`;
    $('inspReason').textContent = `排轴依据: ${cast.reason || '自动求解'}`;
    $('inspCastInput').value = cast.castSec.toFixed(1);

    const isLocked = state.lockedCasts.some((l) =>
      l.memberLabel === cast.memberLabel && l.skillKey === cast.skillKey && Math.abs(l.castSec - cast.castSec) < 0.25);
    $('btnInspUnlock').classList.toggle('hidden', !isLocked && !cast.isLocked);
  }

  function renderTbClusterBar() {
    const box = $('tbClusterBar');
    const clusters = state.solveData?.plan?.tankClusters || [];
    const cl = clusters.find((c) => c.clusterId === state.selectedClusterId);
    if (!cl) {
      box.classList.add('hidden');
      return;
    }
    box.classList.remove('hidden');
    const cur = state.tankbusterOverrides[cl.clusterId] || 'Auto';
    const vulnMeta = (cl.inflictsTankVuln || cl.requiresSwapOrInvuln)
      ? ` · ⚠ 附带 ${cl.tankVulnName || '易伤'} (${cl.tankVulnDurationSec}s) · 需换T或无敌`
      : '';
    $('tbBarTitle').textContent = `死刑 #${cl.clusterId} · ${cl.startSec.toFixed(1)}s~${cl.endSec.toFixed(1)}s ${cl.label} (${cl.hitCount}段)`;
    $('tbBarMeta').textContent = `当前打法: ${tbStratLabel(cl.appliedStrategy)} · 最高裸伤 ${fmtNum(cl.maxRawDamage)} · 状态 ${cl.worstStatus}${vulnMeta}`;
    $('tbBarPills').innerHTML = TB_STRATEGIES.map(([k, lbl]) =>
      `<button type="button" class="f-pill ${cur === k ? 'active' : ''}" data-tb-strat="${k}" data-cid="${cl.clusterId}">${lbl}</button>`).join('');
  }

  function renderWaveTable() {
    const cps = filteredCheckpoints();
    const clustersById = new Map((state.solveData?.plan?.tankClusters || []).map((cl) => [cl.clusterId, cl]));
    const seenClusters = new Set();
    $('waveTableBody').innerHTML = cps.map((c) => {
      const mits = c.activeMitigations.length ? c.activeMitigations.join(', ') : '-';
      const heals = c.healingUsed.length ? c.healingUsed.join(', ') : '-';
      let lineBadge = '全团';
      let tbSelectHtml = '';
      if (c.line === 'Tank') {
        lineBadge = `<span style="color:#93c5fd">${esc(c.tankAssignee || '死刑')}</span>`;
        if (c.tankClusterId > 0 && !seenClusters.has(c.tankClusterId)) {
          seenClusters.add(c.tankClusterId);
          const curStrat = state.tankbusterOverrides[c.tankClusterId] || 'Auto';
          const clObj = clustersById.get(c.tankClusterId);
          const opts = TB_STRATEGIES.map(([k, lbl]) =>
            `<option value="${k}" ${curStrat === k ? 'selected' : ''}>${lbl}</option>`).join('');
          const autoHint = (curStrat === 'Auto' && clObj?.appliedStrategy && clObj.appliedStrategy !== 'Auto')
            ? ` <span class="sub" style="font-size:10.5px;color:#93c5fd">→${esc(tbStratLabel(clObj.appliedStrategy))}</span>`
            : '';
          tbSelectHtml = `<select class="tb-strat-sel" data-cluster-id="${c.tankClusterId}" title="切换该组死刑打法">${opts}</select>${autoHint}`;
        }
      }
      const vulnShort = c.tankVulnType === 'Physical' ? '物理易伤' : (c.tankVulnType === 'Magic' ? '魔法易伤' : '易伤');
      const vulnBadge = c.inflictsTankVuln
        ? ` <span class="status-pill st-Warning" style="font-size:10px;padding:1px 5px" title="${esc(c.tankVulnName || vulnShort)} (${c.tankVulnDurationSec}s)">⚠ ${vulnShort}(${c.tankVulnDurationSec}s)</span>`
        : '';
      const violationBadge = c.isVulnViolation
        ? ` <span class="status-pill st-Lethal" style="font-size:10px;padding:1px 5px" title="${esc(c.vulnNote)}">☠ 易伤致死</span>`
        : '';
      return `<tr>
        <td style="font-family:var(--mono)">${c.snapshotSec.toFixed(1)}s</td>
        <td>${lineBadge}${tbSelectHtml}</td>
        <td><strong>${esc(c.label)}</strong>${vulnBadge}${violationBadge}${c.isScriptedMechanic ? ` <span class="sub">(${esc(c.scriptedNote)})</span>` : ''}${c.isVulnViolation && c.vulnNote ? `<div class="sub" style="color:#fca5a5">${esc(c.vulnNote)}</div>` : ''}</td>
        <td>${esc(c.damageType)}</td>
        <td class="num" style="font-family:var(--mono)">${fmtNum(c.rawDamage)}</td>
        <td class="num" style="font-family:var(--mono)">${c.combinedMultiplier.toFixed(2)}</td>
        <td class="num" style="font-family:var(--mono)">${fmtNum(c.shieldAbsorbed)}</td>
        <td class="num" style="font-family:var(--mono)">${fmtNum(c.netDamage)}</td>
        <td class="num" style="font-family:var(--mono)">${fmtNum(c.hpBefore)}→${fmtNum(c.hpAfter)} (${c.hpAfterPct.toFixed(0)}%)</td>
        <td><span class="status-pill st-${esc(c.status)}">${esc(c.status)}</span></td>
        <td style="font-size:11.5px;max-width:260px">${esc(mits)}</td>
        <td style="font-size:11.5px;max-width:200px;color:#86efac">${esc(heals)}</td>
        <td style="white-space:nowrap">
          <button type="button" class="mini-btn jump-gantt" data-sec="${c.snapshotSec}">定位</button>
          <button type="button" class="mini-btn wave-quick-add" data-sec="${c.snapshotSec}" data-line="${esc(c.line)}" data-label="${esc(c.label)}">＋加技能</button>
        </td>
      </tr>`;
    }).join('');
  }

  function renderPinnedStrip() {
    const strip = $('pinnedStrip');
    const tbEntries = Object.entries(state.tankbusterOverrides);
    if (state.lockedCasts.length === 0 && tbEntries.length === 0) {
      strip.classList.add('hidden');
      strip.innerHTML = '';
      return;
    }
    strip.classList.remove('hidden');
    const chips = state.lockedCasts.map((l, idx) => {
      const sk = state.skills.find((s) => s.key === l.skillKey);
      return `<span class="pinned-chip">📌 ${esc(l.memberLabel)} ${esc(sk?.name || l.skillKey)} @ ${Number(l.castSec).toFixed(1)}s <button type="button" class="strip-unlock" data-idx="${idx}" title="解除锁定">✕</button></span>`;
    }).join('');
    const tbChips = tbEntries.map(([cid, strat]) => {
      const cl = (state.solveData?.plan?.tankClusters || []).find((x) => x.clusterId === Number(cid));
      const clName = cl ? `${cl.startSec.toFixed(0)}s ${cl.label}` : `死刑#${cid}`;
      return `<span class="pinned-chip" style="border-color:#60a5fa;color:#bfdbfe">🛡 ${esc(clName)}: ${esc(tbStratLabel(strat))} <button type="button" class="strip-tb-reset" data-cid="${cid}" title="恢复自动">✕</button></span>`;
    }).join('');
    strip.innerHTML = `<span class="sub">已自定义 (${state.lockedCasts.length + tbEntries.length}):</span>${chips}${tbChips}<button type="button" id="btnStripClear" class="mini-btn" style="margin-left:auto">清空全部</button>`;
  }

  let qpCtx = { memberLabel: '', waveLabel: '', showMemberTabs: false };

  function getMemberSkillsForLevel(memberLabel) {
    const m = memberLabel.match(/\(([^)]+)\)/);
    const job = m ? m[1] : memberLabel.slice(0, 3);
    const role = roleForJob(job);
    const lv = state.solveData?.plan?.summary?.level || getActiveTimelineMeta()?.level || 100;
    const catOrder = { RaidMit: 1, RaidShield: 2, TankPersonal: 3, TankInvuln: 4, RaidHealOgcd: 5, TankHealOgcd: 6, TankHealGcd: 7, RaidHealGcd: 8 };
    return (state.skills || [])
      .filter((s) => lv >= s.minLevel && lv <= s.maxLevel && (
        s.job === job
        || (s.job === 'ALL_TANK' && role === 'Tank')
        || (s.job === 'ALL_MELEE' && role === 'Melee')
        || (s.job === 'ALL_CASTER' && role === 'Caster')
      ))
      .sort((a, b) => (catOrder[a.category] || 9) - (catOrder[b.category] || 9) || a.priority - b.priority);
  }

  function getSkillAvailability(memberLabel, skill, targetSec) {
    const lockedConflict = state.lockedCasts.some((l) =>
      l.memberLabel === memberLabel && l.skillKey === skill.key
      && Math.abs(l.castSec - targetSec) < Math.max(0.5, skill.cooldownSec - 0.1));
    if (lockedConflict) return { status: 'conflict', text: '⚠ 锁定冲突', cls: 'qp-conflict' };

    const autoOverlap = (state.solveData?.plan?.casts || []).some((c) =>
      !c.isLocked && c.memberLabel === memberLabel && c.skillKey === skill.key
      && Math.abs(c.castSec - targetSec) < Math.max(0.5, skill.cooldownSec - 0.1));
    if (autoOverlap) return { status: 'shift', text: '⚡ 将重排自动轴', cls: '' };

    return { status: 'ready', text: '✓ 就绪', cls: '' };
  }

  function renderQuickPopoverContent() {
    const targetSec = Math.max(0, Number($('qpTimeInput').value || 0));
    const slots = state.solveData?.plan?.summary?.partySlots || [];
    if (!qpCtx.memberLabel || !slots.includes(qpCtx.memberLabel)) {
      qpCtx.memberLabel = slots[0] || '';
    }

    $('qpTitle').textContent = qpCtx.waveLabel
      ? `为 ${qpCtx.waveLabel} 加技能`
      : `${qpCtx.memberLabel} · 添加技能`;

    const tabsEl = $('qpMemberTabs');
    tabsEl.classList.toggle('hidden', !qpCtx.showMemberTabs && slots.length <= 1);
    tabsEl.innerHTML = slots.map((s) =>
      `<button type="button" class="f-pill ${s === qpCtx.memberLabel ? 'active' : ''}" data-qp-member="${esc(s)}">${esc(s)}</button>`).join('');

    const skills = getMemberSkillsForLevel(qpCtx.memberLabel);
    $('qpSkillGrid').innerHTML = skills.map((s) => {
      const avail = getSkillAvailability(qpCtx.memberLabel, s, targetSec);
      const mitDesc = s.isInvuln ? '无敌' : (s.physicalMit > 0 || s.magicMit > 0 ? `物${Math.round(s.physicalMit * 100)}%/魔${Math.round(s.magicMit * 100)}%` : (s.shieldMaxHpPct > 0 || s.shieldHpAtLv100 > 0 ? '群/单盾' : '治疗'));
      const statusColor = avail.status === 'ready' ? '#86efac' : (avail.status === 'shift' ? '#93c5fd' : '#fca5a5');
      return `<button type="button" class="qp-skill-btn ${avail.cls}" data-qp-skill="${esc(s.key)}">
        <div style="display:flex;justify-content:space-between;gap:4px">
          <strong>${esc(s.name)}</strong>
          <span style="font-size:10.5px;color:${statusColor}">${avail.text}</span>
        </div>
        <div class="sub">${esc(mitDesc)} · CD ${s.cooldownSec}s · 持 ${s.durationSec}s</div>
      </button>`;
    }).join('');
  }

  function openQuickAdd({ memberLabel, castSec, anchorX, anchorY, showMemberTabs = false, waveLabel = '' }) {
    const slots = state.solveData?.plan?.summary?.partySlots || [];
    qpCtx = {
      memberLabel: memberLabel && slots.includes(memberLabel) ? memberLabel : (slots[0] || ''),
      waveLabel,
      showMemberTabs,
    };
    $('qpTimeInput').value = Math.max(0, Number(castSec || 0)).toFixed(1);
    renderQuickPopoverContent();
    const pop = $('quickPopover');
    pop.classList.remove('hidden');
    const left = Math.max(12, Math.min(window.innerWidth - 425, (anchorX || 200) + 8));
    const top = Math.max(12, Math.min(window.innerHeight - 360, (anchorY || 140) + 8));
    pop.style.left = `${left}px`;
    pop.style.top = `${top}px`;
  }

  function closeQuickAdd() {
    $('quickPopover').classList.add('hidden');
  }

  function openDrawer(drawerId) {
    $('drawerBackdrop').classList.remove('hidden');
    ['partyDrawer', 'importDrawer', 'exportDrawer', 'skillsDrawer'].forEach((id) => {
      $(id).classList.toggle('hidden', id !== drawerId);
    });
  }

  function closeDrawers() {
    $('drawerBackdrop').classList.add('hidden');
    ['partyDrawer', 'importDrawer', 'exportDrawer', 'skillsDrawer'].forEach((id) => $(id).classList.add('hidden'));
  }

  function hpScaleForLevel(lv) {
    if (lv <= 70) return 22000 / 210000;
    if (lv <= 80) return (22000 + ((lv - 70) / 10) * 22000) / 210000;
    if (lv <= 90) return (44000 + ((lv - 80) / 10) * 36000) / 210000;
    if (lv < 100) return (80000 + ((lv - 90) / 10) * 130000) / 210000;
    return 1.0;
  }

  function renderSkillsDrawer() {
    const lv = state.solveData?.plan?.summary?.level || getActiveTimelineMeta()?.level || 100;
    const sqMax = state.squishyMaxHp || 210000;
    const scale = hpScaleForLevel(lv);
    $('skillsLevelTag').textContent = `同步等级 Lv${lv}`;

    const partyRoles = new Set(state.partyJobs.map((j) => roleForJob(j)));
    const partySet = new Set(state.partyJobs);
    const mode = state.skillsFilter;

    const list = (state.skills || []).filter((s) => {
      if (mode === 'Party') {
        if (lv < s.minLevel || lv > s.maxLevel) return false;
        return partySet.has(s.job)
          || (s.job === 'ALL_TANK' && partyRoles.has('Tank'))
          || (s.job === 'ALL_MELEE' && partyRoles.has('Melee'))
          || (s.job === 'ALL_CASTER' && partyRoles.has('Caster'));
      }
      if (mode === 'Tank') return ['ALL_TANK', 'WAR', 'DRK', 'PLD', 'GNB'].includes(s.job);
      if (mode === 'Healer') return ['WHM', 'SCH', 'AST', 'SGE'].includes(s.job);
      if (mode === 'Dps') return ['ALL_MELEE', 'ALL_CASTER', 'BRD', 'MCH', 'DNC', 'MNK', 'RPR', 'RDM', 'PCT', 'SMN'].includes(s.job);
      return true;
    });

    $('skillsCountText').textContent = String(list.length);
    $('skillsTableBody').innerHTML = list.map((s) => {
      const mitStr = s.isInvuln
        ? '<span style="color:#fde68a">无敌</span>'
        : `${Math.round(s.physicalMit * 100)}% / ${Math.round(s.magicMit * 100)}%`;
      const shieldVal = Math.round(sqMax * s.shieldMaxHpPct + s.shieldHpAtLv100 * scale);
      const healVal = Math.round((s.healHpAtLv100 + s.hotTotalHpAtLv100) * scale);
      const shStr = [
        shieldVal > 0 ? `盾${fmtNum(shieldVal)}` : '',
        healVal > 0 ? `奶${fmtNum(healVal)}` : '',
      ].filter(Boolean).join(' + ') || '-';
      const cdStr = s.charges > 1 ? `${s.cooldownSec}s ×${s.charges}` : `${s.cooldownSec}s`;
      const gcdTag = s.gcdTax > 0 ? ' <span class="badge-mini">GCD</span>' : '';
      return `<tr>
        <td><strong>${esc(s.job)}</strong></td>
        <td><strong>${esc(s.name)}</strong>${gcdTag} <span class="sub">(${s.actionId})</span></td>
        <td style="font-family:var(--mono)">${s.minLevel}~${s.maxLevel}</td>
        <td><span class="sub">${esc(s.scope)}</span> · ${esc(s.category)}</td>
        <td class="num" style="font-family:var(--mono)">${cdStr}</td>
        <td class="num" style="font-family:var(--mono)">${s.durationSec}s</td>
        <td class="num" style="font-family:var(--mono)">${mitStr}</td>
        <td class="num" style="font-family:var(--mono)">${shStr}</td>
        <td>${esc(s.stackGroup || '-')}</td>
      </tr>`;
    }).join('');
  }

  function renderPartyDrawer() {
    const grid = $('partySlotsGrid');
    grid.innerHTML = state.partyJobs.map((job, idx) => {
      const opts = ALL_JOBS.map((j) => `<option value="${j}" ${j === job ? 'selected' : ''}>${j}</option>`).join('');
      return `<label class="field"><span>位置 ${idx + 1}</span><select class="party-job-sel" data-idx="${idx}">${opts}</select></label>`;
    }).join('');

    $('inpSquishyHp').value = state.squishyMaxHp || 210000;
    $('inpTankHp').value = state.tankMaxHp || 340000;
    $('inpMarginPct').value = Math.round(state.safetyMarginPct * 100);
    $('chkEarlyLookahead').checked = state.enableEarlyCastLookahead;

    const slots = state.solveData?.plan?.summary?.partySlots || state.partyJobs.map((j, i) => `${j}#${i + 1}`);
    $('lockMemberSelect').innerHTML = slots.map((s) => `<option value="${esc(s)}">${esc(s)}</option>`).join('');
    refreshLockSkillSelect();
    renderLockedList();
  }

  function refreshLockSkillSelect() {
    const memberLabel = $('lockMemberSelect').value || '';
    const m = memberLabel.match(/\(([^)]+)\)/);
    const job = m ? m[1] : memberLabel.slice(0, 3);
    const role = roleForJob(job);
    const lv = state.solveData?.plan?.summary?.level || 100;

    const matching = state.skills.filter((s) =>
      lv >= s.minLevel && lv <= s.maxLevel && (
        s.job === job
        || (s.job === 'ALL_TANK' && role === 'Tank')
        || (s.job === 'ALL_MELEE' && role === 'Melee')
        || (s.job === 'ALL_CASTER' && role === 'Caster')
      ));
    $('lockSkillSelect').innerHTML = matching.map((s) =>
      `<option value="${esc(s.key)}">${esc(s.name)} (CD ${s.cooldownSec}s)</option>`).join('');
  }

  function renderLockedList() {
    $('lockCountText').textContent = String(state.lockedCasts.length);
    const el = $('lockedList');
    if (state.lockedCasts.length === 0) {
      el.innerHTML = '<div class="sub">暂无手动锁定技能</div>';
      return;
    }
    el.innerHTML = state.lockedCasts.map((l, idx) => {
      const sk = state.skills.find((s) => s.key === l.skillKey);
      return `<div class="lock-item">
        <span><strong>${esc(l.memberLabel)}</strong> · ${esc(sk?.name || l.skillKey)} @ <code>${Number(l.castSec).toFixed(1)}s</code></span>
        <button type="button" class="mini-btn rm-lock" data-idx="${idx}">✕</button>
      </div>`;
    }).join('');
  }

  function renderExportText() {
    const plan = state.solveData?.plan;
    if (!plan) return;
    const sum = plan.summary;
    const fmt = state.exportFmt;
    if (fmt === 'json') {
      $('exportArea').value = JSON.stringify(plan, null, 2);
      return;
    }
    if (fmt === 'text') {
      const lines = [
        `# ${sum.timelineName} (Lv${sum.level}) 自动减伤与排奶表`,
        `# 阵容: ${sum.partySlots.join(' / ')}`,
        '',
        ...plan.casts.map((c) =>
          `${fmtTime(c.castSec)} (${c.castSec.toFixed(1)}s) | ${c.memberLabel} | ${c.skillName} | ${c.reason}`),
      ];
      $('exportArea').value = lines.join('\n');
      return;
    }
    const md = [
      `## ${sum.timelineName} (Lv${sum.level}) 减伤与排奶表`,
      `- 阵容: ${sum.partySlots.join(' / ')}`,
      `- 生存: 全团 ${sum.raidSafeCount}安全/${sum.raidWarningCount}警/${sum.raidLethalCount}死 | 死刑 ${sum.tankSafeCount}安全/${sum.tankWarningCount}警/${sum.tankLethalCount}死`,
      '',
      '| 时间 | 成员 | 技能 | 覆盖波次 | 说明 |',
      '|---:|---|---|---:|---|',
      ...plan.casts.map((c) =>
        `| ${c.castSec.toFixed(1)}s | ${c.memberLabel} | ${c.skillName} | ${c.coveredCheckpointCount} | ${c.reason} |`),
    ];
    $('exportArea').value = md.join('\n');
  }

  // Event Wiring
  $('dutyStrip').addEventListener('click', (e) => {
    const btn = e.target.closest('.dmg-pill');
    if (!btn) return;
    if (btn.dataset.duty) {
      const duty = (state.catalog?.duties || []).find((d) => d.dutyKey === btn.dataset.duty);
      if (duty?.recommendedLogId) {
        selectTimeline(duty.recommendedLogId);
        solveCurrent();
      }
      return;
    }
    if (btn.dataset.id) {
      selectTimeline(btn.dataset.id);
      solveCurrent();
    }
  });

  $('logStrip').addEventListener('click', (e) => {
    if (e.target.closest('#btnJumpMissing')) {
      [...$('viewTabs').querySelectorAll('.tab')].forEach((b) => b.classList.toggle('active', b.dataset.view === 'catalog'));
      $('view-gantt').classList.add('hidden');
      $('view-table').classList.add('hidden');
      $('view-catalog').classList.remove('hidden');
      renderCatalogTable();
      return;
    }
    const btn = e.target.closest('.log-pill');
    if (!btn) return;
    selectTimeline(btn.dataset.id);
    solveCurrent();
  });

  $('chkPartialOnly').addEventListener('change', (e) => {
    state.partialOnly = e.target.checked;
    renderCatalogTable();
  });

  $('lineFilterPills').addEventListener('click', (e) => {
    const btn = e.target.closest('.f-pill');
    if (!btn) return;
    state.lineFilter = btn.dataset.line;
    [...$('lineFilterPills').querySelectorAll('.f-pill')].forEach((b) => b.classList.toggle('active', b === btn));
    renderGantt();
    renderWaveTable();
  });

  $('chkHighRaw').addEventListener('change', (e) => {
    state.highRawOnly = e.target.checked;
    renderGantt();
    renderWaveTable();
  });

  $('chkWarnOnly').addEventListener('change', (e) => {
    state.warnOnly = e.target.checked;
    renderGantt();
    renderWaveTable();
  });

  $('searchInput').addEventListener('input', (e) => {
    state.searchText = e.target.value;
    renderGantt();
    renderWaveTable();
    renderCatalogTable();
  });

  $('viewTabs').addEventListener('click', (e) => {
    const btn = e.target.closest('.tab');
    if (!btn) return;
    const view = btn.dataset.view;
    [...$('viewTabs').querySelectorAll('.tab')].forEach((b) => b.classList.toggle('active', b === btn));
    $('view-gantt').classList.toggle('hidden', view !== 'gantt');
    $('view-table').classList.toggle('hidden', view !== 'table');
    $('view-catalog').classList.toggle('hidden', view !== 'catalog');
  });

  $('windowBar').addEventListener('click', (e) => {
    const btn = e.target.closest('.win-pill');
    if (!btn) return;
    state.windowStart = Number(btn.dataset.start);
    state.windowEnd = Number(btn.dataset.end);
    renderWindowBar();
    renderGantt();
  });

  let suppressNextPillClick = false;
  let dragCtx = null;

  $('swimlanesContainer').addEventListener('mousedown', (e) => {
    const pill = e.target.closest('.cast-pill');
    if (!pill || e.button !== 0) return;
    const cast = (state.solveData?.plan?.casts || []).find((c) => c.castId === pill.dataset.castId);
    const track = pill.closest('.swimlane-track');
    if (!cast || !track) return;
    dragCtx = {
      pill,
      cast,
      trackRect: track.getBoundingClientRect(),
      startX: e.clientX,
      origLeftPct: parseFloat(pill.style.left || '0'),
      moved: false,
      newSec: cast.castSec,
    };
  });

  window.addEventListener('mousemove', (e) => {
    if (!dragCtx) return;
    const dx = e.clientX - dragCtx.startX;
    if (!dragCtx.moved && Math.abs(dx) < 5) return;
    dragCtx.moved = true;
    dragCtx.pill.classList.add('dragging');
    const wSpan = Math.max(10, state.windowEnd - state.windowStart);
    const deltaSec = (dx / Math.max(1, dragCtx.trackRect.width)) * wSpan;
    const newSec = Math.max(0, Math.round((dragCtx.cast.castSec + deltaSec) * 2) / 2);
    dragCtx.newSec = newSec;
    const newLeftPct = ((newSec - state.windowStart) / wSpan) * 100;
    dragCtx.pill.style.left = `${Math.max(0, Math.min(98, newLeftPct)).toFixed(2)}%`;

    const badge = $('dragBadge');
    badge.textContent = `${dragCtx.cast.skillName} → ${newSec.toFixed(1)}s (松开即锁定重算)`;
    badge.style.left = `${Math.min(window.innerWidth - 220, e.clientX + 12)}px`;
    badge.style.top = `${Math.max(10, e.clientY - 28)}px`;
    badge.classList.remove('hidden');
  });

  window.addEventListener('mouseup', async () => {
    if (!dragCtx) return;
    const ctx = dragCtx;
    dragCtx = null;
    $('dragBadge').classList.add('hidden');
    ctx.pill.classList.remove('dragging');
    if (!ctx.moved) return;

    suppressNextPillClick = true;
    setTimeout(() => { suppressNextPillClick = false; }, 60);

    state.lockedCasts = state.lockedCasts.filter((l) =>
      !(l.memberLabel === ctx.cast.memberLabel && l.skillKey === ctx.cast.skillKey && Math.abs(l.castSec - ctx.cast.castSec) < 0.25));
    state.lockedCasts.push({ skillKey: ctx.cast.skillKey, memberLabel: ctx.cast.memberLabel, castSec: ctx.newSec });
    state.selectedCastId = null;
    await solveCurrent();
    showToast(`已移动并锁定 ${ctx.cast.memberLabel} ${ctx.cast.skillName} @ ${ctx.newSec.toFixed(1)}s`);
  });

  $('swimlanesContainer').addEventListener('click', (e) => {
    if (suppressNextPillClick) return;
    const pill = e.target.closest('.cast-pill');
    if (pill) {
      closeQuickAdd();
      state.selectedCastId = pill.dataset.castId;
      renderGantt();
      renderInspector();
      return;
    }
    const track = e.target.closest('.swimlane-track');
    if (!track) return;
    const rect = track.getBoundingClientRect();
    const ratio = Math.max(0, Math.min(1, (e.clientX - rect.left) / Math.max(1, rect.width)));
    const rawSec = state.windowStart + ratio * Math.max(10, state.windowEnd - state.windowStart);
    const snappedSec = Math.max(0, Math.round(rawSec * 2) / 2);
    openQuickAdd({
      memberLabel: track.dataset.member,
      castSec: snappedSec,
      anchorX: e.clientX,
      anchorY: e.clientY,
      showMemberTabs: false,
    });
  });

  $('pinnedStrip').addEventListener('click', async (e) => {
    if (e.target.closest('#btnStripClear')) {
      state.lockedCasts = [];
      state.tankbusterOverrides = {};
      await solveCurrent();
      showToast('已清空全部自定义锁定与死刑打法');
      return;
    }
    const tbBtn = e.target.closest('.strip-tb-reset');
    if (tbBtn) {
      delete state.tankbusterOverrides[Number(tbBtn.dataset.cid)];
      await solveCurrent();
      showToast('已恢复该组死刑为自动打法');
      return;
    }
    const btn = e.target.closest('.strip-unlock');
    if (!btn) return;
    state.lockedCasts.splice(Number(btn.dataset.idx), 1);
    await solveCurrent();
    showToast('已解除锁定并重新求解');
  });

  $('bossTrack').addEventListener('click', (e) => {
    const bar = e.target.closest('.wave-bar');
    if (!bar || bar.dataset.cpLine !== 'Tank') return;
    const idx = Number(bar.dataset.cpIdx);
    const cp = (state.solveData?.plan?.checkpoints || []).find((c) => c.index === idx && c.line === 'Tank');
    if (!cp || !cp.tankClusterId) return;
    state.selectedClusterId = cp.tankClusterId;
    renderTbClusterBar();
  });

  $('tbBarPills').addEventListener('click', async (e) => {
    const btn = e.target.closest('[data-tb-strat]');
    if (!btn) return;
    const cid = Number(btn.dataset.cid);
    const strat = btn.dataset.tbStrat;
    if (strat === 'Auto') delete state.tankbusterOverrides[cid];
    else state.tankbusterOverrides[cid] = strat;
    await solveCurrent();
    showToast(`死刑 #${cid} 已切换为 ${tbStratLabel(strat)}`);
  });

  $('waveTableBody').addEventListener('change', async (e) => {
    const sel = e.target.closest('.tb-strat-sel');
    if (!sel) return;
    const cid = Number(sel.dataset.clusterId);
    const strat = sel.value;
    if (strat === 'Auto') delete state.tankbusterOverrides[cid];
    else state.tankbusterOverrides[cid] = strat;
    await solveCurrent();
    showToast(`死刑 #${cid} 已切换为 ${tbStratLabel(strat)}`);
  });

  $('btnQpClose').addEventListener('click', closeQuickAdd);
  document.querySelectorAll('.qp-nudge').forEach((btn) => {
    btn.addEventListener('click', () => {
      const cur = Number($('qpTimeInput').value || 0);
      $('qpTimeInput').value = Math.max(0, cur + Number(btn.dataset.delta)).toFixed(1);
      renderQuickPopoverContent();
    });
  });
  $('qpTimeInput').addEventListener('input', renderQuickPopoverContent);
  $('qpMemberTabs').addEventListener('click', (e) => {
    const btn = e.target.closest('[data-qp-member]');
    if (!btn) return;
    qpCtx.memberLabel = btn.dataset.qpMember;
    renderQuickPopoverContent();
  });
  $('qpSkillGrid').addEventListener('click', async (e) => {
    const btn = e.target.closest('[data-qp-skill]');
    if (!btn) return;
    const skillKey = btn.dataset.qpSkill;
    const castSec = Math.max(0, Number($('qpTimeInput').value || 0));
    const sk = state.skills.find((s) => s.key === skillKey);
    state.lockedCasts = state.lockedCasts.filter((l) =>
      !(l.memberLabel === qpCtx.memberLabel && l.skillKey === skillKey && Math.abs(l.castSec - castSec) < 0.25));
    state.lockedCasts.push({ skillKey, memberLabel: qpCtx.memberLabel, castSec });
    const member = qpCtx.memberLabel;
    closeQuickAdd();
    await solveCurrent();
    showToast(`已添加并锁定 ${member} ${sk?.name || skillKey} @ ${castSec.toFixed(1)}s`);
  });
  document.addEventListener('keydown', (e) => {
    if (e.key === 'Escape') closeQuickAdd();
  });
  document.addEventListener('mousedown', (e) => {
    const pop = $('quickPopover');
    if (pop.classList.contains('hidden')) return;
    if (pop.contains(e.target) || e.target.closest('.swimlane-track') || e.target.closest('.wave-quick-add') || e.target.closest('#btnQuickLock'))
      return;
    closeQuickAdd();
  });

  // Boss Wave hover tooltip
  $('bossTrack').addEventListener('mousemove', (e) => {
    const bar = e.target.closest('.wave-bar');
    const tip = $('waveTooltip');
    if (!bar) {
      tip.classList.add('hidden');
      return;
    }
    const idx = Number(bar.dataset.cpIdx);
    const line = bar.dataset.cpLine;
    const cp = (state.solveData?.plan?.checkpoints || []).find((c) => c.index === idx && c.line === line);
    if (!cp) return;
    tip.innerHTML = `
      <div><strong>${cp.snapshotSec.toFixed(1)}s · ${esc(cp.label)}</strong> <span class="status-pill st-${esc(cp.status)}">${esc(cp.status)}</span></div>
      <div class="sub">${esc(cp.line === 'Tank' ? `坦克死刑 · 承伤 ${cp.tankAssignee || 'Tank'} · 打法 ${tbStratLabel(cp.tankStrategy)}` : '全团 AOE')} · ${esc(cp.damageType)}</div>
      <div>裸伤 ${fmtNum(cp.rawDamage)} × ${cp.combinedMultiplier.toFixed(2)} - 盾 ${fmtNum(cp.shieldAbsorbed)} = <strong>净伤 ${fmtNum(cp.netDamage)}</strong></div>
      <div>血线: ${fmtNum(cp.hpBefore)} → ${fmtNum(cp.hpAfter)} (${cp.hpAfterPct.toFixed(0)}%)</div>
      <div class="sub" style="margin-top:3px">减伤: ${esc(cp.activeMitigations.join(', ') || '无')}</div>
    `;
    tip.style.left = `${Math.min(window.innerWidth - 360, e.clientX + 12)}px`;
    tip.style.top = `${Math.max(10, e.clientY + 14)}px`;
    tip.classList.remove('hidden');
  });
  $('bossTrack').addEventListener('mouseleave', () => $('waveTooltip').classList.add('hidden'));

  document.querySelectorAll('.insp-nudge').forEach((btn) => {
    btn.addEventListener('click', () => {
      const cur = Number($('inspCastInput').value || 0);
      const next = Math.max(0, cur + Number(btn.dataset.delta));
      $('inspCastInput').value = next.toFixed(1);
    });
  });

  $('btnInspLock').addEventListener('click', async () => {
    const cast = (state.solveData?.plan?.casts || []).find((c) => c.castId === state.selectedCastId);
    if (!cast) return;
    const newSec = Math.max(0, Number($('inspCastInput').value || cast.castSec));
    state.lockedCasts = state.lockedCasts.filter((l) =>
      !(l.memberLabel === cast.memberLabel && l.skillKey === cast.skillKey && Math.abs(l.castSec - cast.castSec) < 0.25));
    state.lockedCasts.push({ skillKey: cast.skillKey, memberLabel: cast.memberLabel, castSec: newSec });
    await solveCurrent();
    showToast(`已锁定 ${cast.memberLabel} ${cast.skillName} @ ${newSec.toFixed(1)}s 并重新求解`);
  });

  $('btnInspUnlock').addEventListener('click', async () => {
    const cast = (state.solveData?.plan?.casts || []).find((c) => c.castId === state.selectedCastId);
    if (!cast) return;
    state.lockedCasts = state.lockedCasts.filter((l) =>
      !(l.memberLabel === cast.memberLabel && l.skillKey === cast.skillKey && Math.abs(l.castSec - cast.castSec) < 0.25));
    await solveCurrent();
    showToast(`已解除锁定 ${cast.skillName}`);
  });

  $('waveTableBody').addEventListener('click', (e) => {
    const quickBtn = e.target.closest('.wave-quick-add');
    if (quickBtn) {
      const snapSec = Number(quickBtn.dataset.sec || 0);
      const slots = state.solveData?.plan?.summary?.partySlots || [];
      const defaultMember = quickBtn.dataset.line === 'Tank'
        ? (slots.find((s) => s.startsWith('MT(') || s.startsWith('ST(')) || slots[0])
        : (slots.find((s) => s.startsWith('H1(') || s.startsWith('H2(')) || slots[0]);
      openQuickAdd({
        memberLabel: defaultMember,
        castSec: Math.max(0, Math.round((snapSec - 1.0) * 2) / 2),
        anchorX: e.clientX - 240,
        anchorY: e.clientY + 10,
        showMemberTabs: true,
        waveLabel: `${snapSec.toFixed(1)}s ${quickBtn.dataset.label || ''}`,
      });
      return;
    }
    const btn = e.target.closest('.jump-gantt');
    if (!btn) return;
    const sec = Number(btn.dataset.sec || 0);
    const dur = state.solveData?.plan?.summary?.durationSec || 180;
    const s = Math.floor(sec / 180) * 180;
    state.windowStart = s;
    state.windowEnd = Math.min(Math.ceil(dur), s + 180);
    [...$('viewTabs').querySelectorAll('.tab')].forEach((b) => b.classList.toggle('active', b.dataset.view === 'gantt'));
    $('view-gantt').classList.remove('hidden');
    $('view-table').classList.add('hidden');
    $('view-catalog').classList.add('hidden');
    renderWindowBar();
    renderGantt();
  });

  // Drawers
  $('btnOpenSkillsDrawer').addEventListener('click', () => { renderSkillsDrawer(); openDrawer('skillsDrawer'); });
  $('skillsFilterPills').addEventListener('click', (e) => {
    const btn = e.target.closest('.f-pill');
    if (!btn) return;
    state.skillsFilter = btn.dataset.sk;
    [...$('skillsFilterPills').querySelectorAll('.f-pill')].forEach((b) => b.classList.toggle('active', b === btn));
    renderSkillsDrawer();
  });
  $('btnOpenPartyDrawer').addEventListener('click', () => { renderPartyDrawer(); openDrawer('partyDrawer'); });
  $('btnQuickLock').addEventListener('click', (e) => {
    const rect = e.currentTarget.getBoundingClientRect();
    openQuickAdd({
      memberLabel: state.solveData?.plan?.summary?.partySlots?.[0] || '',
      castSec: Math.max(0, state.windowStart + 10),
      anchorX: rect.left,
      anchorY: rect.bottom + 4,
      showMemberTabs: true,
    });
  });
  $('btnOpenImportDrawer').addEventListener('click', () => openDrawer('importDrawer'));
  $('btnOpenExportDrawer').addEventListener('click', () => { renderExportText(); openDrawer('exportDrawer'); });
  $('btnResolve').addEventListener('click', solveCurrent);

  $('drawerBackdrop').addEventListener('click', closeDrawers);
  document.querySelectorAll('.drawer-close').forEach((b) => b.addEventListener('click', closeDrawers));

  $('partySlotsGrid').addEventListener('change', (e) => {
    const sel = e.target.closest('.party-job-sel');
    if (!sel) return;
    state.partyJobs[Number(sel.dataset.idx)] = sel.value;
  });

  $('btnResetParty').addEventListener('click', () => {
    state.partyJobs = [...state.defaultPartyJobs];
    renderPartyDrawer();
  });

  $('lockMemberSelect').addEventListener('change', refreshLockSkillSelect);

  $('btnAddLock').addEventListener('click', () => {
    const memberLabel = $('lockMemberSelect').value;
    const skillKey = $('lockSkillSelect').value;
    const castSec = Math.max(0, Number($('lockTimeInput').value || 0));
    if (!memberLabel || !skillKey) return;
    state.lockedCasts.push({ skillKey, memberLabel, castSec });
    renderLockedList();
  });

  $('lockedList').addEventListener('click', (e) => {
    const btn = e.target.closest('.rm-lock');
    if (!btn) return;
    state.lockedCasts.splice(Number(btn.dataset.idx), 1);
    renderLockedList();
  });

  $('btnClearLocks').addEventListener('click', () => {
    state.lockedCasts = [];
    renderLockedList();
  });

  $('btnApplyPartySolve').addEventListener('click', async () => {
    state.squishyMaxHp = Number($('inpSquishyHp').value || 210000);
    state.tankMaxHp = Number($('inpTankHp').value || 340000);
    state.safetyMarginPct = Math.max(0.01, Math.min(0.45, Number($('inpMarginPct').value || 15) / 100));
    state.enableEarlyCastLookahead = $('chkEarlyLookahead').checked;
    closeDrawers();
    await solveCurrent();
    showToast('已按新阵容与血量重新求解');
  });

  $('btnDoImport').addEventListener('click', async () => {
    const urlOrCode = $('impUrl').value.trim();
    const fightVal = $('impFightId').value.trim();
    const apiKey = $('impApiKey').value.trim();
    const customId = $('impCustomId').value.trim();
    if (!urlOrCode) {
      $('impStatus').textContent = '请输入 FFLogs 报告链接或 Code';
      return;
    }
    $('btnDoImport').disabled = true;
    $('impStatus').textContent = '正在从 FFLogs 抓取伤害事件并聚簇...';
    try {
      const summary = await apiJson('/api/mitigation/extract-fflogs', {
        method: 'POST',
        body: JSON.stringify({
          urlOrCode,
          fightId: fightVal ? Number(fightVal) : null,
          apiKey: apiKey || null,
          customId: customId || null,
        }),
      });
      state.timelines = await apiJson('/api/mitigation/timelines');
      selectTimeline(summary.id);
      closeDrawers();
      await solveCurrent();
      showToast(`已导入 ${summary.name} (${summary.eventCount} 波次)`);
    } catch (err) {
      $('impStatus').textContent = `导入失败: ${err.message}`;
    } finally {
      $('btnDoImport').disabled = false;
    }
  });

  $('exportTabs').addEventListener('click', (e) => {
    const btn = e.target.closest('.f-pill');
    if (!btn) return;
    state.exportFmt = btn.dataset.fmt;
    [...$('exportTabs').querySelectorAll('.f-pill')].forEach((b) => b.classList.toggle('active', b === btn));
    renderExportText();
  });

  $('btnCopyExport').addEventListener('click', async () => {
    await navigator.clipboard.writeText($('exportArea').value);
    showToast('已复制到剪贴板');
  });

  $('btnDownloadJson').addEventListener('click', () => {
    if (!state.solveData?.plan) return;
    const blob = new Blob([JSON.stringify(state.solveData.plan, null, 2)], { type: 'application/json' });
    const a = document.createElement('a');
    a.href = URL.createObjectURL(blob);
    a.download = `${state.selectedId || 'mitigation'}.plan.json`;
    a.click();
    URL.revokeObjectURL(a.href);
  });

  bootstrap();
})();
