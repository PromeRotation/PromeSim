(() => {
  const JOB_PROFILES = {
    WAR: {
      label: 'WAR 战士',
      gaugeLabel: '兽魂',
      overcapLabel: '兽魂溢出',
      sweepTitle: '参数矩阵扫表（技速 × 起手 × 猛攻保留）',
      cleanDiagText: '未检测到明显结构性扣分（无裸打、解放完整、红斩不断档、零溢出）。',
      openers: [
        ['lv100', 'Lv100 完整起手'],
        ['none', 'None（直接走常规 Resolver）'],
        ['onslaught', '猛攻突进起手'],
        ['lv90', 'Lv90 完整起手'],
        ['lv80', 'Lv80 完整起手'],
        ['lv70', 'Lv70 完整起手'],
      ],
      defaultAcr: {
        opener: 'lv100',
        enablePotion: true,
        prePullPotion: false,
        potionLeadTimeMs: 2500,
        prePullOnslaught: false,
        reserveOnslaught: true,
        onslaughtReservedCharges: 1,
        burstGcdWindow: 1.25,
        surgingRefreshLeft: 15.0,
        dumpBurstQt: false,
      },
    },
    PLD: {
      label: 'PLD 骑士',
      gaugeLabel: '忠义',
      overcapLabel: '资源溢出',
      sweepTitle: '参数矩阵扫表（技速 × 起手 × 调停保留）',
      cleanDiagText: '未检测到明显结构性扣分（战逃/绝对统治对齐、无卡 GCD、零溢出）。',
      openers: [
        ['default', '默认起手 (3G 沥血先手)'],
        ['2g', '2G 起手'],
        ['1g', '1G 起手'],
        ['lv100', 'Lv100 完整起手'],
        ['lv90', 'Lv90 完整起手'],
        ['lv80', 'Lv80 完整起手'],
        ['lv70', 'Lv70 完整起手'],
        ['none', 'None（直接走常规 Resolver）'],
      ],
      defaultAcr: {
        opener: 'default',
        enablePotion: true,
        prePullPotion: false,
        potionLeadTimeMs: 6000,
        align60Qt: true,
        interveneReservedCharges: 1,
        prePullHolySpirit: false,
        prePullIntervene: false,
        saveResourcesQt: false,
      },
    },
    DRK: {
      label: 'DRK 暗骑',
      gaugeLabel: '暗血',
      overcapLabel: '暗血溢出',
      sweepTitle: '参数矩阵扫表（技速 × 起手 × 暗影使者延迟）',
      cleanDiagText: '未检测到明显结构性扣分（掠影/血乱/使者对齐团辅、无断暗黑、零溢出）。',
      openers: [
        ['lv100', 'Lv100 完整起手'],
        ['meteor', '妖星起手'],
        ['plunge', '暗影步突进起手'],
        ['none', 'None（直接走常规 Resolver）'],
        ['lv90', 'Lv90 完整起手'],
        ['lv80', 'Lv80 完整起手'],
        ['lv70', 'Lv70 完整起手'],
      ],
      defaultAcr: {
        opener: 'lv100',
        enablePotion: true,
        prePullPotion: false,
        potionLeadTimeMs: 6000,
        prePullPlunge: false,
        highEndMpReserve: 9600,
        mpOvercapThreshold: 7600,
        darksideRefreshThreshold: 15.0,
        shadowbringerDelayAfterLivingShadowSeconds: 4.5,
        dumpBurstQt: false,
        saveResourcesQt: false,
      },
    },
  };

  const state = {
    job: 'WAR',
    adapters: [],
    adapterId: null,
    meta: null,
    paletteById: new Map(),
    currentSim: null,
    currentSuite: null,
    experiments: [],
    statsSource: '默认',
    gcdMs: 2500,
    slotA: null,
    slotB: null,
    compareOpen: false,
    plannerSteps: [],
    plannerSelectedIdx: -1,
    lastOptimize: null,
    timelines: [],
    zoomPxPerSec: 32,
    acrByJob: {
      WAR: { ...JOB_PROFILES.WAR.defaultAcr },
      PLD: { ...JOB_PROFILES.PLD.defaultAcr },
      DRK: { ...JOB_PROFILES.DRK.defaultAcr },
    },
  };

  const $ = (id) => document.getElementById(id);

  function showToast(msg, ms = 2600) {
    const el = $('toast');
    el.textContent = msg;
    el.classList.remove('hidden');
    clearTimeout(showToast._t);
    showToast._t = setTimeout(() => el.classList.add('hidden'), ms);
  }

  async function api(url, body = null) {
    const opts = body == null
      ? { method: 'GET' }
      : { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) };
    const res = await fetch(url, opts);
    const data = await res.json();
    if (!res.ok) throw new Error(data?.error || `HTTP ${res.status}`);
    return data;
  }

  function escapeHtml(s) {
    return String(s).replace(/[&<>"']/g, (m) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[m]));
  }

  function readStats() {
    return {
      level: Number($('statLevel').value) || 100,
      skillSpeed: Number($('statSks').value) || 420,
      criticalHit: Number($('statCrit').value) || 2850,
      directHit: Number($('statDh').value) || 1350,
      determination: Number($('statDet').value) || 2100,
      tenacity: Number($('statTen').value) || 750,
      networkLockTaxMs: Number($('statLockTax').value) || 50,
      includeAutoAttacks: $('statAutoAttack').checked,
    };
  }

  function readAcr() {
    const numOr = (el, fallback) => {
      const v = Number(el.value);
      return Number.isFinite(v) ? v : fallback;
    };
    const cfg = {
      opener: $('acrOpener').value,
      enablePotion: $('acrPotion').checked,
      prePullPotion: $('acrPrePullPot').checked,
      potionLeadTimeMs: Math.max(0, numOr($('acrPotionLeadMs'), state.job === 'WAR' ? 2500 : 6000)),
      // WAR
      prePullOnslaught: $('acrPrePullOnslaught').checked,
      reserveOnslaught: $('acrReserveQt').checked,
      onslaughtReservedCharges: Math.max(0, numOr($('acrReserveCount'), 1)),
      burstGcdWindow: numOr($('acrBurstWindow'), 1.25),
      surgingRefreshLeft: numOr($('acrSurgingLeft'), 15.0),
      // PLD
      align60Qt: $('pldAlign60Qt').checked,
      interveneReservedCharges: Math.max(0, numOr($('pldInterveneReserve'), 1)),
      prePullHolySpirit: $('pldPrePullHolySpirit').checked,
      prePullIntervene: $('pldPrePullIntervene').checked,
      // DRK
      prePullPlunge: $('drkPrePullPlunge').checked,
      highEndMpReserve: numOr($('drkHighEndMp'), 9600),
      mpOvercapThreshold: numOr($('drkOvercapMp'), 7600),
      darksideRefreshThreshold: numOr($('drkDarksideRefresh'), 15.0),
      shadowbringerDelayAfterLivingShadowSeconds: Math.max(0, numOr($('drkShadowbringerDelay'), 4.5)),
      // 共享但按职业分开渲染的 QT
      dumpBurstQt: state.job === 'DRK' ? $('drkDumpBurst').checked : $('acrDumpBurst').checked,
      saveResourcesQt: state.job === 'PLD' ? $('pldSaveResourcesQt').checked : state.job === 'DRK' ? $('drkSaveResourcesQt').checked : false,
    };
    state.acrByJob[state.job] = { ...cfg };
    return cfg;
  }

  function getJobProfile(jobKey) {
    if (JOB_PROFILES[jobKey]) return JOB_PROFILES[jobKey];
    const opt = document.querySelector(`#jobSelect option[value="${jobKey}"]`);
    const label = opt ? opt.textContent : jobKey;
    return {
      label,
      gaugeLabel: '量谱',
      overcapLabel: '资源溢出',
      sweepTitle: `参数矩阵扫表（${jobKey} 技速 × 起手策略）`,
      cleanDiagText: '未检测到明显结构性扣分（无裸打、无卡 GCD、零溢出）。',
      openers: [
        ['default', '默认起手（自动匹配）'],
        ['lv100', 'Lv100 起手'],
        ['none', 'None（直接走常规循环）'],
      ],
      defaultAcr: {
        opener: 'default',
        enablePotion: true,
        prePullPotion: false,
        potionLeadTimeMs: 2500,
      },
    };
  }

  function applyJobUi(jobKey) {
    const profile = getJobProfile(jobKey);
    const saved = state.acrByJob[jobKey] || profile.defaultAcr;

    $('drawerJobBadge').textContent = profile.label;
    $('sweepTitle').textContent = profile.sweepTitle;

    // 切换各职业专属控件显隐
    document.querySelectorAll('[data-job-only]').forEach((el) => {
      el.classList.toggle('hidden', el.dataset.jobOnly !== jobKey);
    });

    // 重建起手下拉选项并恢复该职业记忆的设置
    $('acrOpener').innerHTML = profile.openers
      .map(([v, t]) => `<option value="${v}">${escapeHtml(t)}</option>`)
      .join('');
    const validOpener = profile.openers.some(([v]) => v === saved.opener) ? saved.opener : profile.defaultAcr.opener;
    $('acrOpener').value = validOpener;

    $('acrPotion').checked = saved.enablePotion ?? true;
    $('acrPrePullPot').checked = saved.prePullPotion ?? false;
    $('acrPotionLeadMs').value = saved.potionLeadTimeMs ?? profile.defaultAcr.potionLeadTimeMs;

    if (jobKey === 'WAR') {
      $('acrReserveQt').checked = saved.reserveOnslaught ?? true;
      $('acrReserveCount').value = saved.onslaughtReservedCharges ?? 1;
      $('acrSurgingLeft').value = saved.surgingRefreshLeft ?? 15.0;
      $('acrBurstWindow').value = saved.burstGcdWindow ?? 1.25;
      $('acrPrePullOnslaught').checked = saved.prePullOnslaught ?? false;
      $('acrDumpBurst').checked = saved.dumpBurstQt ?? false;
    } else if (jobKey === 'PLD') {
      $('pldAlign60Qt').checked = saved.align60Qt ?? true;
      $('pldInterveneReserve').value = saved.interveneReservedCharges ?? 1;
      $('pldSaveResourcesQt').checked = saved.saveResourcesQt ?? false;
      $('pldPrePullHolySpirit').checked = saved.prePullHolySpirit ?? false;
      $('pldPrePullIntervene').checked = saved.prePullIntervene ?? false;
    } else if (jobKey === 'DRK') {
      $('drkHighEndMp').value = saved.highEndMpReserve ?? 9600;
      $('drkOvercapMp').value = saved.mpOvercapThreshold ?? 7600;
      $('drkDarksideRefresh').value = saved.darksideRefreshThreshold ?? 15.0;
      $('drkShadowbringerDelay').value = saved.shadowbringerDelayAfterLivingShadowSeconds ?? 4.5;
      $('drkPrePullPlunge').checked = saved.prePullPlunge ?? false;
      $('drkDumpBurst').checked = saved.dumpBurstQt ?? false;
      $('drkSaveResourcesQt').checked = saved.saveResourcesQt ?? false;
    }
  }

  function parseDowntimes(raw) {
    if (!raw || !raw.trim()) return null;
    const list = [];
    for (const seg of raw.split(/[,，;；]/)) {
      const m = seg.trim().match(/^(\d+(?:\.\d+)?)\s*[-~]\s*(\d+(?:\.\d+)?)$/);
      if (m) list.push({ startSec: Number(m[1]), endSec: Number(m[2]), label: `停手 ${m[1]}-${m[2]}s` });
    }
    return list.length ? list : null;
  }

  function buildEncounter(preset, durationOverride = null) {
    if (typeof preset === 'string' && preset.startsWith('timeline:')) {
      const id = preset.slice('timeline:'.length);
      const saved = state.timelines.find((t) => t.id === id);
      const dur = durationOverride || Number($('encDuration').value) || (saved ? Math.round(saved.durationSec) : 480);
      return {
        preset: 'custom',
        timelineId: id,
        durationSec: dur,
        targetCount: Number($('encTargets').value) || 1,
        enablePartyBuffs: true,
        partyBuffFirstSec: 7.5,
        partyBuffPeriodSec: 120.0,
        partyBuffDurationSec: 20.0,
      };
    }

    const dur = durationOverride || Number($('encDuration').value) || 600;
    const first = preset === 'raid_2gcd' ? 5.0 : preset === 'raid_3gcd' ? 7.5 : preset === 'downtime' ? 7.5 : 0;
    return {
      preset,
      durationSec: dur,
      targetCount: Number($('encTargets').value) || 1,
      enablePartyBuffs: preset !== 'dummy',
      partyBuffFirstSec: first,
      partyBuffPeriodSec: 120.0,
      partyBuffDurationSec: 20.0,
      customDowntimes: parseDowntimes($('encDowntimes').value),
    };
  }

  async function refreshTimelines(selectId = null) {
    try {
      const list = await api('/api/timelines');
      state.timelines = Array.isArray(list) ? list : [];
      const grp = $('savedTimelinesGroup');
      if (grp) {
        grp.innerHTML = state.timelines
          .map((t) => `<option value="timeline:${escapeHtml(t.id)}">${escapeHtml(t.name)} (${Math.round(t.durationSec)}s)</option>`)
          .join('');
      }
      if (selectId && $('quickScenarioSelect')) {
        $('quickScenarioSelect').value = `timeline:${selectId}`;
      }
    } catch (_) {
      // 忽略旧版后端未重启时的 404
    }
  }

  function getActiveAdapter() {
    return state.adapters.find((a) => a.adapterId === state.adapterId) || null;
  }

  function formatShortTime(iso) {
    if (!iso) return '';
    const d = new Date(iso);
    if (Number.isNaN(d.getTime())) return '';
    return d.toLocaleTimeString('zh-CN', { hour12: false });
  }

  function renderAdapters(adapters, preferredId = null) {
    state.adapters = Array.isArray(adapters) ? adapters : [];
    const eligible = state.adapters.filter((a) =>
      (a.supportedJobs || []).some((j) => String(j).toUpperCase() === state.job));
    const sel = $('adapterSelect');
    if (!sel) return;

    sel.innerHTML = eligible.map((a) => {
      const tag = a.isExternal ? '外部' : '内置';
      return `<option value="${escapeHtml(a.adapterId)}">[${tag}] ${escapeHtml(a.displayName)} (${escapeHtml(a.adapterId)})</option>`;
    }).join('');

    const targetId = preferredId && eligible.some((a) => a.adapterId === preferredId)
      ? preferredId
      : (state.adapterId && eligible.some((a) => a.adapterId === state.adapterId)
        ? state.adapterId
        : (eligible[0]?.adapterId || null));

    state.adapterId = targetId;
    if (targetId) sel.value = targetId;

    const active = getActiveAdapter();
    sel.classList.toggle('pill-adapter-ext', Boolean(active?.isExternal));
    if (active) {
      const timeInfo = active.fileLastWriteUtc ? `\nDLL 编译时间: ${new Date(active.fileLastWriteUtc).toLocaleString('zh-CN')}` : '';
      const loadedInfo = active.loadedAtUtc ? `\n热加载时间: ${new Date(active.loadedAtUtc).toLocaleString('zh-CN')}` : '';
      const pathInfo = active.assemblyPath ? `\n路径: ${active.assemblyPath}` : '\n内置默认插件';
      sel.title = `当前 ACR: ${active.displayName} (${active.adapterId}) v${active.version}${pathInfo}${timeInfo}${loadedInfo}`;
    }
  }

  async function reloadAdapters() {
    const btn = $('btnReloadAdapters');
    btn.disabled = true;
    try {
      const qs = new URLSearchParams({ job: state.job });
      if (state.adapterId) qs.set('adapterId', state.adapterId);
      const res = await api(`/api/adapters/reload?${qs.toString()}`, {});
      renderAdapters(res.adapters, res.activeAdapterId);
      updateContextStrip();
      const active = getActiveAdapter();
      const t = formatShortTime(active?.fileLastWriteUtc || active?.loadedAtUtc);
      const warnSuffix = res.warnings?.length ? ` · 警告 ${res.warnings.length} 条` : '';
      showToast(`已热重载外部插件 (${res.loadedExternalCount} 个，卸载旧上下文 ${res.unloadedContexts} 个) · 当前 ${active?.displayName || res.activeAdapterId}${t ? ' @ ' + t : ''}${warnSuffix}`, 3600);
      await runSuite(false);
      if (state.currentSim) await runTimeline();
    } catch (err) {
      showToast(`热重载失败: ${err.message}`, 4000);
    } finally {
      btn.disabled = false;
    }
  }

  function updateContextStrip() {
    const st = readStats();
    const acr = readAcr();
    const active = getActiveAdapter();
    const adapterText = active
      ? `ACR ${active.displayName}[${active.isExternal ? '外部' : '内置'}]`
      : `ACR ${state.adapterId || 'default'}`;
    const jobExtra = state.job === 'PLD'
      ? `60对齐${acr.align60Qt ? '开' : '关'} · 调停留 ${acr.interveneReservedCharges}层`
      : state.job === 'DRK'
        ? `留蓝 ${acr.highEndMpReserve} · 使者延迟 ${acr.shadowbringerDelayAfterLivingShadowSeconds}s`
        : state.job === 'WAR'
          ? `保留猛攻 ${acr.reserveOnslaught ? acr.onslaughtReservedCharges + '层' : '关'}`
          : '通用职业模式';
    $('configSummary').textContent =
      `${adapterText} · ${state.job} · Lv${st.level} · GCD ${(state.gcdMs / 1000).toFixed(2)}s (SkS ${st.skillSpeed}) · 起手 ${acr.opener} · ${acr.enablePotion ? '爆发药开' : '爆发药关'} · ${jobExtra} · 属性: ${state.statsSource}`;
  }

  async function refreshStatPreview() {
    try {
      const p = await api('/api/gcd-preview', readStats());
      state.gcdMs = p.gcdMs;
      $('gcdBadge').textContent = `GCD ${(p.gcdMs / 1000).toFixed(2)}s`;
      $('statMathLine').textContent = `暴击 ${p.critChancePct}% (x${p.critMultiplier}) · 直击 ${p.directHitChancePct}% · 信念 x${p.determinationMultiplier}`;
      updateContextStrip();
    } catch (_) {}
  }

  function switchTab(name) {
    document.querySelectorAll('#mainTabs .tab').forEach((b) => b.classList.toggle('active', b.dataset.tab === name));
    document.querySelectorAll('.tab-view').forEach((v) => v.classList.toggle('active', v.id === `tab-${name}`));
    if (name === 'workflow') refreshExperiments();
    if (name === 'timeline' && state.compareOpen) renderCompare();
  }

  function toggleDrawer(open) {
    $('settingsDrawer').classList.toggle('hidden', !open);
    $('drawerBackdrop').classList.toggle('hidden', !open);
  }

  // ===== TAB 1: 总控台 =====
  async function runSuite(saveAsExperiment = false) {
    let expName = null, authorNote = null;
    if (saveAsExperiment) {
      expName = window.prompt('输入实验名称（首个实验自动成为基线）：', `Human-${$('acrOpener').value}-SkS${$('statSks').value}`);
      if (expName === null) return;
      authorNote = window.prompt('可选备注：', '') || '';
    }

    const btn = saveAsExperiment ? $('btnSaveExp') : $('btnQuickSuite');
    btn.disabled = true;
    try {
      const resp = await api('/api/suite/run', {
        job: state.job,
        adapterId: state.adapterId,
        suiteId: `${state.job.toLowerCase()}_default`,
        stats: readStats(),
        statsSource: state.statsSource,
        acr: readAcr(),
        saveAsExperiment,
        experimentName: expName,
        author: 'Human',
        authorNote,
      });
      state.currentSuite = resp.suiteResult;
      renderSuite(resp.suiteResult);
      if (resp.savedExperiment) {
        await refreshExperiments();
        showToast(`已保存 ${resp.savedExperiment.id} (${resp.savedExperiment.status})`);
      } else {
        showToast(`三场景体检完成 (${resp.suiteResult.elapsedMs} ms)`);
      }
    } catch (err) {
      showToast(`体检失败: ${err.message}`, 4000);
    } finally {
      btn.disabled = false;
    }
  }

  function renderSuite(res) {
    $('compositeChip').textContent = `综合 EP/s ${res.compositeEpPerSecond.toFixed(2)}`;
    $('suiteSubtitle').textContent = `10 分钟木桩 · 2GCD / 3GCD 严格 120s 团辅 · 耗时 ${res.elapsedMs} ms · 点击任意卡片看时间轴`;

    const gate = res.gate;
    const gateEl = $('gateBanner');
    if (gate) {
      gateEl.classList.remove('hidden', 'banner-pass', 'banner-fail');
      gateEl.classList.add(gate.passed ? 'banner-pass' : 'banner-fail');
      gateEl.textContent = gate.passed
        ? `硬门禁 PASS：相对基线 [${gate.baselineName}] 综合 ${gate.compositeDeltaPct >= 0 ? '+' : ''}${gate.compositeDeltaPct.toFixed(2)}%，所有场景无越界退化。`
        : `硬门禁 FAIL：${gate.failureReasons.join('；')}`;
    } else {
      gateEl.classList.add('hidden');
    }

    const deltaMap = new Map((gate?.scenarioDeltas || []).map((d) => [d.scenarioId, d]));
    const scPreset = { dummy_600: 'dummy', raid_2gcd_600: 'raid_2gcd', raid_3gcd_600: 'raid_3gcd' };

    $('scenarioCards').innerHTML = res.scenarios.map((s) => {
      const d = deltaMap.get(s.scenarioId);
      const badge = d
        ? `<span class="status-tag ${d.passed ? 'st-approved' : 'st-rejected'}">${d.deltaPct >= 0 ? '+' : ''}${d.deltaPct.toFixed(2)}%</span>`
        : `<span class="status-tag st-baseline">10 分钟</span>`;
      const issues = s.diagnostics.length === 0 ? '无扣分项' : `${s.diagnostics.length} 项待修`;
      return `
        <div class="sc-card" data-preset="${scPreset[s.scenarioId] || 'raid_3gcd'}">
          <div class="sc-top">
            <span class="sc-name">${escapeHtml(s.scenarioName)}</span>
            ${badge}
          </div>
          <div class="sc-eps">${s.effectivePotencyPerSecond.toFixed(2)}<span>EP/s</span></div>
          <div class="sc-meta">团辅 ${s.raidBuffSharePct.toFixed(1)}% · GCD ${s.gcdUptimePct.toFixed(1)}% · Clip ${s.totalClipMs}ms · 溢出 ${s.gaugeOvercapTotal}</div>
          <div class="sc-foot">
            <span class="sub">${issues}</span>
            <span style="color:var(--accent);font-size:12px;font-weight:600">查看时间轴 →</span>
          </div>
        </div>`;
    }).join('');

    // 扣分诊断（去重合并同类，只保留最核心的前 5 条，保持首屏干净）
    const diagEl = $('diagList');
    if (!res.topDiagnostics || res.topDiagnostics.length === 0) {
      const cleanTxt = getJobProfile(state.job).cleanDiagText;
      diagEl.innerHTML = `<div class="empty">${escapeHtml(cleanTxt)}</div>`;
    } else {
      diagEl.innerHTML = res.topDiagnostics.slice(0, 5).map((d) => `
        <div class="diag-row ${d.severity === 'High' ? 'diag-high' : ''}">
          <div>
            <div class="diag-title">${escapeHtml(d.summary)}</div>
            <div class="diag-sub">${escapeHtml(d.suggestedSourceHint || '-')}</div>
          </div>
          <div class="diag-loss">-${Math.round(d.estimatedLossPotency)} 威</div>
        </div>`).join('');
    }
  }

  async function refreshExperiments() {
    try {
      const list = await api('/api/experiments');
      state.experiments = list || [];
      const pending = state.experiments.filter((e) => e.status === 'PendingReview').length;
      const badge = $('pendingBadge');
      badge.textContent = `${pending}`;
      badge.classList.toggle('hidden', pending === 0);
      renderExperiments();
    } catch (_) {}
  }

  function renderExperiments() {
    const el = $('expList');
    const onlyCur = $('expFilterCurrentJob')?.checked ?? true;
    const expectedSuite = `${state.job.toLowerCase()}_default`;
    const list = onlyCur
      ? state.experiments.filter((e) => (e.suiteId || 'war_default').toLowerCase() === expectedSuite)
      : state.experiments;
    if (!list.length) {
      el.innerHTML = `<div class="empty">当前职业（${state.job}）暂无实验记录，点上方「保存为基线 / 实验」建立首个基线。</div>`;
      return;
    }

    el.innerHTML = list.slice(0, 8).map((e) => {
      const stCls = e.status === 'Baseline' ? 'st-baseline' : e.status === 'PendingReview' ? 'st-pending' : e.status === 'Approved' ? 'st-approved' : 'st-rejected';
      const gateTxt = e.gate ? `${e.gate.passed ? 'PASS' : 'FAIL'} (${e.gate.compositeDeltaPct >= 0 ? '+' : ''}${e.gate.compositeDeltaPct.toFixed(2)}%)` : '初始基线';
      const note = [e.authorNote, e.humanReviewNote ? `批注: ${e.humanReviewNote}` : ''].filter(Boolean).join(' · ');
      const expJob = (e.suiteId || 'war_default').split('_')[0].toUpperCase();
      return `
        <div class="exp-row">
          <div class="exp-top">
            <span class="exp-name"><span class="pill-muted" style="margin-right:6px">${escapeHtml(expJob)}</span>${escapeHtml(e.name)}</span>
            <div class="actions">
              <span class="pill-muted">${escapeHtml(e.author)}</span>
              <span class="status-tag ${stCls}">${e.status}</span>
            </div>
          </div>
          <div class="exp-meta">综合 ${e.compositeEpPerSecond.toFixed(2)} EP/s · ${gateTxt} · ${escapeHtml(e.statsSource)}</div>
          ${note ? `<div class="exp-note">${escapeHtml(note)}</div>` : ''}
          <div class="exp-foot">
            <span class="exp-meta">${e.id}</span>
            <div class="actions">
              ${e.status !== 'Baseline' ? `<button class="btn btn-primary btn-xs exp-act" data-act="approve" data-id="${e.id}">批准为基线</button>` : ''}
              ${e.status !== 'Rejected' ? `<button class="btn btn-ghost btn-xs exp-act" data-act="reject" data-id="${e.id}">驳回</button>` : ''}
            </div>
          </div>
        </div>`;
    }).join('');
  }

  // ===== TAB 2: 时间轴与对比 =====
  async function runTimeline(preset = null, mode = null) {
    const resolvedMode = mode || 'acr';
    const p = preset || $('quickScenarioSelect').value;
    if (preset) $('quickScenarioSelect').value = preset;
    if (resolvedMode === 'sequence' && state.plannerSteps.length === 0) {
      showToast('手工排轴为空，请先导入或添加技能');
      return;
    }

    const resp = await api('/api/simulate', {
      job: state.job,
      mode: resolvedMode,
      adapterId: state.adapterId,
      stats: readStats(),
      encounter: buildEncounter(p),
      acr: readAcr(),
      sequence: resolvedMode === 'sequence' ? state.plannerSteps : null,
    });
    state.currentSim = resp;
    renderTimeline(resp);
  }

  function renderTimeline(sim) {
    const r = sim.report;
    const profile = getJobProfile(state.job);
    $('timelineTitle').textContent = r.driverName;
    $('timelineSubtitle').textContent = `${r.encounterName} · GCD ${(r.gcdMs / 1000).toFixed(2)}s · ${sim.elapsedMs} ms`;

    $('mainMetrics').innerHTML = `
      <div class="kpi"><div class="kpi-label">每秒期望威力</div><div class="kpi-val">${r.effectivePotencyPerSecond.toFixed(2)}</div><div class="kpi-sub">总EP ${Math.round(r.totalEffectivePotency).toLocaleString()}</div></div>
      <div class="kpi"><div class="kpi-label">团辅威力占比</div><div class="kpi-val">${r.raidBuffEffectivePotencyShare.toFixed(1)}%</div><div class="kpi-sub">GCD ${r.gcdCount} / oGCD ${r.ogcdCount}</div></div>
      <div class="kpi"><div class="kpi-label">GCD 覆盖率</div><div class="kpi-val">${r.gcdUptimePercent.toFixed(2)}%</div><div class="kpi-sub">卡 GCD ${r.totalClipMs} ms</div></div>
      <div class="kpi"><div class="kpi-label">${profile.overcapLabel}</div><div class="kpi-val">${r.gaugeOvercapTotal}</div><div class="kpi-sub">${(sim.diagnostics || []).length} 条诊断</div></div>`;

    const warnEl = $('timelineWarn');
    const msgs = [...(sim.warnings || []), ...(sim.diagnostics || []).slice(0, 2).map((d) => `[诊断] ${d.summary}`)];
    if (msgs.length) {
      warnEl.classList.remove('hidden');
      warnEl.innerHTML = msgs.map(escapeHtml).join('<br>');
    } else {
      warnEl.classList.add('hidden');
    }

    renderGantt($('ganttCanvas'), sim, state.zoomPxPerSec);
    $('breakdownBody').innerHTML = (r.breakdown || []).map((b) => `
      <tr>
        <td><strong>${escapeHtml(b.name)}</strong></td>
        <td class="num">${b.count}</td>
        <td class="num">${Math.round(b.totalRawPotency).toLocaleString()}</td>
        <td class="num">${b.totalEffectivePotency.toFixed(1)}</td>
        <td class="num">${b.sharePercent.toFixed(1)}%</td>
      </tr>`).join('');
  }

  function renderGantt(container, sim, pxPerSec) {
    const r = sim.report;
    const minMs = Math.min(0, ...(r.timeline.length ? [r.timeline[0].timeMs] : [0]));
    const offsetSec = Math.max(0, -minMs / 1000) + 1;
    const widthPx = Math.max(720, Math.ceil((r.durationMs / 1000 + offsetSec + 3) * pxPerSec));
    container.style.width = `${widthPx}px`;
    const toX = (ms) => Math.round((ms / 1000 + offsetSec) * pxPerSec);

    const parts = ['<div class="gantt-ruler">'];
    const step = pxPerSec >= 44 ? 5 : 10;
    for (let s = 0; s <= Math.ceil(r.durationMs / 1000); s += step) {
      const m = Math.floor(s / 60), sec = String(s % 60).padStart(2, '0');
      parts.push(`<div class="tick ${s % 60 === 0 ? 'tick-major' : ''}" style="left:${toX(s * 1000)}px">${m}:${sec}</div>`);
    }
    parts.push('</div>');

    for (const w of sim.raidBuffWindows || []) {
      const x = toX(w.startMs), ww = Math.max(2, toX(w.endMs) - x);
      parts.push(`<div class="band band-raid" style="left:${x}px;width:${ww}px"><span>${escapeHtml(w.label)}</span></div>`);
    }
    for (const dt of sim.downtimeWindows || []) {
      const x = toX(dt.startMs), ww = Math.max(2, toX(dt.endMs) - x);
      parts.push(`<div class="band band-dt" style="left:${x}px;width:${ww}px"><span>${escapeHtml(dt.label)}</span></div>`);
    }

    const gcdW = Math.max(24, Math.round((r.gcdMs / 1000) * pxPerSec) - 2);
    const ogcdW = Math.max(20, Math.round(0.65 * pxPerSec) - 1);
    r.timeline.forEach((c, idx) => {
      const cls = c.isItem ? 'cast-item' : c.isGcd ? (c.guaranteedCritDh ? 'cast-burst' : 'cast-gcd') : 'cast-ogcd';
      const w = c.isGcd ? gcdW : (c.isItem ? Math.max(ogcdW, Math.round(1.3 * pxPerSec)) : ogcdW);
      parts.push(`<div class="cast-block ${cls}${c.clipMs > 0 ? ' cast-clip' : ''}" data-idx="${idx}" style="left:${toX(c.timeMs)}px;width:${w}px">${escapeHtml(c.name)}</div>`);
    });

    container.innerHTML = parts.join('');
    container._tl = r.timeline;
  }

  function bindTooltip(container) {
    const tt = $('tooltip');
    container.addEventListener('mousemove', (e) => {
      const blk = e.target.closest('.cast-block');
      if (!blk || !container._tl) { tt.classList.add('hidden'); return; }
      const c = container._tl[Number(blk.dataset.idx)];
      if (!c) return;
      const gaugeName = (JOB_PROFILES[state.job] || JOB_PROFILES.WAR).gaugeLabel;
      tt.innerHTML = `
        <div class="tt-title">${escapeHtml(c.name)}</div>
        <div class="tt-row"><span>时间</span><span>${(c.timeMs / 1000).toFixed(2)}s</span></div>
        <div class="tt-row"><span>裸威 / 期望EP</span><span>${Math.round(c.rawPotency)} / ${c.effectivePotency.toFixed(1)}</span></div>
        <div class="tt-row"><span>${gaugeName} / 卡GCD</span><span>${c.gaugeAfter} / ${c.clipMs}ms</span></div>
        <div class="tt-buffs">快照 Buff: ${escapeHtml(c.activeBuffSummary || '-')}</div>`;
      tt.classList.remove('hidden');
      tt.style.left = `${Math.min(window.innerWidth - 310, e.clientX + 14)}px`;
      tt.style.top = `${Math.min(window.innerHeight - 150, e.clientY + 14)}px`;
    });
    container.addEventListener('mouseleave', () => tt.classList.add('hidden'));
  }

  function setCompareOpen(open) {
    state.compareOpen = open;
    $('comparePanel').classList.toggle('hidden', !open);
    $('btnToggleCompare').textContent = open ? '收起 A/B 对比' : '展开 A/B 对比';
    if (open) renderCompare();
  }

  function pinSlot(slot, sim) {
    if (!sim) { showToast('请先运行仿真'); return; }
    if (slot === 'A') state.slotA = sim; else state.slotB = sim;
    $('abBadge').classList.toggle('hidden', !(state.slotA && state.slotB));
    showToast(`已设为方案 ${slot}`);
    if (state.slotA && state.slotB) setCompareOpen(true);
    else if (state.compareOpen) renderCompare();
  }

  function renderCompare() {
    const a = state.slotA, b = state.slotB;
    $('abNames').textContent = `A: ${a ? a.report.driverName : '未设'}  vs  B: ${b ? b.report.driverName : '未设'}`;
    if (a) renderGantt($('ganttA'), a, Math.max(20, state.zoomPxPerSec - 4)); else $('ganttA').innerHTML = '';
    if (b) renderGantt($('ganttB'), b, Math.max(20, state.zoomPxPerSec - 4)); else $('ganttB').innerHTML = '';

    if (!a || !b) {
      $('abDeltaRow').innerHTML = '<div class="empty">请分别点「设为 A」和「设为 B」后查看差异。</div>';
      $('abSkillDiffBody').innerHTML = '';
      return;
    }

    const ra = a.report, rb = b.report;
    const dEps = rb.effectivePotencyPerSecond - ra.effectivePotencyPerSecond;
    const dPct = ra.effectivePotencyPerSecond > 0 ? dEps / ra.effectivePotencyPerSecond * 100 : 0;
    const dRaid = rb.raidBuffEffectivePotencyShare - ra.raidBuffEffectivePotencyShare;
    const dClip = rb.totalClipMs - ra.totalClipMs;
    const fmt = (v, unit = '', inv = false) => {
      const ok = inv ? v <= 0 : v >= 0;
      return `<span class="${Math.abs(v) < 1e-6 ? '' : (ok ? 'pos' : 'neg')}">${v > 0 ? '+' : ''}${v.toFixed(2)}${unit}</span>`;
    };

    $('abDeltaRow').innerHTML = `
      <div class="kpi"><div class="kpi-label">Δ EP/s (B − A)</div><div class="kpi-val">${fmt(dEps)}</div><div class="kpi-sub">${fmt(dPct, '%')}</div></div>
      <div class="kpi"><div class="kpi-label">Δ 团辅占比</div><div class="kpi-val">${fmt(dRaid, '%')}</div><div class="kpi-sub">${ra.raidBuffEffectivePotencyShare.toFixed(1)}% → ${rb.raidBuffEffectivePotencyShare.toFixed(1)}%</div></div>
      <div class="kpi"><div class="kpi-label">Δ 卡 GCD</div><div class="kpi-val">${fmt(dClip, 'ms', true)}</div><div class="kpi-sub">${ra.totalClipMs} → ${rb.totalClipMs} ms</div></div>`;

    const mapA = new Map((ra.breakdown || []).map((x) => [x.actionId, x]));
    const mapB = new Map((rb.breakdown || []).map((x) => [x.actionId, x]));
    const rows = [...new Set([...mapA.keys(), ...mapB.keys()])].map((id) => {
      const sa = mapA.get(id), sb = mapB.get(id);
      return { name: (sb || sa).name, ca: sa?.count || 0, cb: sb?.count || 0, dc: (sb?.count || 0) - (sa?.count || 0), de: (sb?.totalEffectivePotency || 0) - (sa?.totalEffectivePotency || 0) };
    }).sort((x, y) => Math.abs(y.de) - Math.abs(x.de));

    $('abSkillDiffBody').innerHTML = rows.map((r) => `
      <tr>
        <td><strong>${escapeHtml(r.name)}</strong></td>
        <td class="num">${r.ca}</td><td class="num">${r.cb}</td>
        <td class="num ${r.dc > 0 ? 'pos' : r.dc < 0 ? 'neg' : ''}">${r.dc > 0 ? '+' : ''}${r.dc}</td>
        <td class="num ${r.de > 0.1 ? 'pos' : r.de < -0.1 ? 'neg' : ''}">${r.de > 0 ? '+' : ''}${r.de.toFixed(1)}</td>
      </tr>`).join('');
  }

  // ===== 排轴器 =====
  function renderPalette() {
    $('skillPalette').innerHTML = (state.meta?.warPalette || []).map((p) =>
      `<button class="pal-btn" data-id="${p.id}" data-gcd="${p.isGcd}" data-item="${p.isItem}"><span class="pal-dot pal-${p.category}"></span>${escapeHtml(p.name)}</button>`
    ).join('');
  }

  function renderPlanner() {
    $('plannerCount').textContent = `${state.plannerSteps.length} 步`;
    const el = $('sequenceList');
    if (!state.plannerSteps.length) {
      el.innerHTML = '<div class="empty">点击「导入当前时间轴」或上方技能开始编辑</div>';
      return;
    }
    el.innerHTML = state.plannerSteps.map((s, i) => {
      const info = state.paletteById.get(s.actionId);
      const name = info ? info.name : `#${s.actionId}`;
      return `<span class="seq-chip${i === state.plannerSelectedIdx ? ' selected' : ''}" data-i="${i}">
        <span>${i + 1}. ${escapeHtml(name)}</span>
        <button class="seq-ctl seq-l">◀</button><button class="seq-ctl seq-r">▶</button><button class="seq-ctl seq-d">×</button>
      </span>`;
    }).join('');
  }

  // ===== TAB 3: 自动寻优 =====
  async function runSweep() {
    const btn = $('btnRunSweep');
    btn.disabled = true;
    try {
      const sksList = $('sweepSksInput').value.split(/[,，\s]+/).map(Number).filter((n) => Number.isFinite(n) && n >= 364);
      const resp = await api('/api/sweep', {
        job: state.job,
        adapterId: state.adapterId,
        stats: readStats(),
        encounter: buildEncounter($('quickScenarioSelect').value),
        skillSpeedTiers: sksList,
        enablePotion: $('acrPotion').checked,
      });
      $('sweepSummary').textContent = `${resp.encounterName} · ${resp.count} 组并行完成 (${resp.elapsedMs} ms)`;
      $('sweepBody').innerHTML = resp.rows.map((r, i) => `
        <tr>
          <td class="num">${r.rank}</td>
          <td><strong>${escapeHtml(r.label)}</strong></td>
          <td class="num">${(r.gcdMs / 1000).toFixed(2)}s</td>
          <td class="num"><strong>${r.effectivePotencyPerSecond.toFixed(2)}</strong></td>
          <td class="num">${r.raidBuffSharePct.toFixed(1)}%</td>
          <td class="num">${r.totalClipMs}ms</td>
          <td>
            <button class="btn btn-outline btn-xs sw-act" data-act="load" data-i="${i}">看轴</button>
            <button class="btn btn-ghost btn-xs sw-act" data-act="A" data-i="${i}">设A</button>
            <button class="btn btn-ghost btn-xs sw-act" data-act="B" data-i="${i}">设B</button>
          </td>
        </tr>`).join('');
      $('sweepBody')._rows = resp.rows;
    } catch (err) {
      showToast(`扫表失败: ${err.message}`, 4000);
    } finally {
      btn.disabled = false;
    }
  }

  async function runOptimize() {
    const btn = $('btnRunOptimize');
    btn.disabled = true;
    try {
      const dur = Number($('optDuration').value) || 180;
      const resp = await api('/api/optimize', {
        job: state.job,
        adapterId: state.adapterId,
        stats: readStats(),
        encounter: buildEncounter($('quickScenarioSelect').value, dur),
        beamWidth: 48,
      });
      state.lastOptimize = resp;
      $('optMetrics').innerHTML = `
        <div class="kpi"><div class="kpi-label">理论最优 EP/s</div><div class="kpi-val pos">${resp.optimal.report.effectivePotencyPerSecond.toFixed(2)}</div><div class="kpi-sub">${resp.evaluatedStates.toLocaleString()} 状态 · ${resp.searchElapsedMs}ms</div></div>
        <div class="kpi"><div class="kpi-label">真实 ACR (无药同条件)</div><div class="kpi-val">${resp.acrBaseline.report.effectivePotencyPerSecond.toFixed(2)}</div><div class="kpi-sub">相对上限 ${resp.acrVsOptimalPct >= 0 ? '+' : ''}${resp.acrVsOptimalPct.toFixed(2)}%</div></div>`;
      $('optActions').classList.remove('hidden');
      showToast(`寻优完成 (${resp.searchElapsedMs} ms)`);
    } catch (err) {
      showToast(`寻优失败: ${err.message}`, 4000);
    } finally {
      btn.disabled = false;
    }
  }

  async function syncFromDalamud() {
    const btn = $('btnSyncDalamud');
    btn.disabled = true;
    try {
      const snap = await api('/api/dalamud/player');
      if (!snap.available || !snap.loggedIn) {
        showToast(snap.error || '卫月 MCP 未连接', 3500);
        return;
      }
      if (snap.effectiveLevel > 0) $('statLevel').value = snap.effectiveLevel;
      if (snap.skillSpeed > 0) $('statSks').value = snap.skillSpeed;
      if (snap.criticalHit > 0) $('statCrit').value = snap.criticalHit;
      if (snap.directHit > 0) $('statDh').value = snap.directHit;
      if (snap.determination > 0) $('statDet').value = snap.determination;
      if (snap.tenacity > 0) $('statTen').value = snap.tenacity;
      state.statsSource = `卫月 (${snap.classJobName} Lv${snap.effectiveLevel})`;
      const detectedJob = /骑士|Paladin|PLD/i.test(snap.classJobName) ? 'PLD'
        : /暗黑骑士|暗骑|Dark Knight|DRK/i.test(snap.classJobName) ? 'DRK'
        : /战士|Warrior|WAR/i.test(snap.classJobName) ? 'WAR'
        : null;
      if (detectedJob && detectedJob !== state.job) {
        $('jobSelect').value = detectedJob;
        await switchJob(detectedJob, false);
      }
      await refreshStatPreview();
      showToast(`已同步实机面板：${snap.classJobName} Lv${snap.effectiveLevel} · SkS ${snap.skillSpeed}`);
    } catch (err) {
      showToast(`同步失败: ${err.message}`, 4000);
    } finally {
      btn.disabled = false;
    }
  }

  async function switchJob(newJob, runChecks = true) {
    // 先保存旧职业表单状态
    readAcr();
    state.job = newJob;
    applyJobUi(newJob);
    const qs = new URLSearchParams({ job: state.job });
    if (state.adapterId) qs.set('adapterId', state.adapterId);
    state.meta = await api(`/api/meta?${qs.toString()}`);
    renderAdapters(state.meta.adapters, state.meta.activeAdapterId);
    state.paletteById = new Map(state.meta.warPalette.map((p) => [p.id, p]));
    state.plannerSteps = [];
    state.plannerSelectedIdx = -1;
    renderPalette();
    renderPlanner();
    renderExperiments();
    $('sweepBody').innerHTML = '';
    $('sweepSummary').textContent = '点击「开始扫表」运行并行测试。';
    $('optMetrics').innerHTML = '';
    $('optActions').classList.add('hidden');
    await refreshStatPreview();
    if (runChecks) {
      await runSuite(false);
      await runTimeline(null);
      showToast(`已切换职业：${getJobProfile(state.job).label}`);
    }
  }

  // ===== 初始化 =====
  async function init() {
    applyJobUi(state.job);
    state.meta = await api(`/api/meta?job=${encodeURIComponent(state.job)}`);
    renderAdapters(state.meta.adapters, state.meta.activeAdapterId);
    $('buildBadge').textContent = `sqpack ${state.meta.gameBuildVersion}`;
    state.paletteById = new Map(state.meta.warPalette.map((p) => [p.id, p]));
    renderPalette();
    await refreshStatPreview();

    $('mainTabs').addEventListener('click', (e) => {
      const b = e.target.closest('.tab');
      if (b) switchTab(b.dataset.tab);
    });

    $('jobSelect').addEventListener('change', async (e) => {
      await switchJob(e.target.value, true);
    });

    $('adapterSelect').addEventListener('change', async (e) => {
      state.adapterId = e.target.value;
      renderAdapters(state.adapters, state.adapterId);
      updateContextStrip();
      const active = getActiveAdapter();
      showToast(`已切换 ACR 适配器：${active?.displayName || state.adapterId}`);
      await runSuite(false);
      if (state.currentSim) await runTimeline();
    });

    $('btnReloadAdapters').addEventListener('click', reloadAdapters);

    $('expFilterCurrentJob').addEventListener('change', renderExperiments);

    document.querySelectorAll('.sks-preset').forEach((btn) => {
      btn.addEventListener('click', () => {
        $('statSks').value = btn.dataset.sks;
        refreshStatPreview();
      });
    });

    $('btnOpenDrawer').addEventListener('click', () => toggleDrawer(true));
    $('btnCloseDrawer').addEventListener('click', () => toggleDrawer(false));
    $('drawerBackdrop').addEventListener('click', () => toggleDrawer(false));
    $('btnApplyDrawer').addEventListener('click', async () => {
      toggleDrawer(false);
      await refreshStatPreview();
      await runSuite(false);
      if (state.currentSim) await runTimeline();
    });

    [
      'statLevel', 'statSks', 'statCrit', 'statDh', 'statDet', 'statTen',
      'acrOpener', 'acrPotion', 'acrPotionLeadMs',
      'acrReserveQt', 'acrReserveCount', 'acrSurgingLeft', 'acrBurstWindow',
      'pldAlign60Qt', 'pldInterveneReserve', 'pldSaveResourcesQt',
      'drkHighEndMp', 'drkOvercapMp', 'drkDarksideRefresh', 'drkShadowbringerDelay',
    ].forEach((id) => {
      const el = $(id);
      if (el) el.addEventListener('input', refreshStatPreview);
      if (el && (el.type === 'checkbox' || el.tagName === 'SELECT')) el.addEventListener('change', refreshStatPreview);
    });

    $('btnSyncDalamud').addEventListener('click', syncFromDalamud);
    $('btnQuickSuite').addEventListener('click', () => runSuite(false));
    $('btnSaveExp').addEventListener('click', () => runSuite(true));
    $('btnRefreshExp').addEventListener('click', async () => { await refreshExperiments(); showToast('已刷新实验账本'); });
    $('btnCopyAiBrief').addEventListener('click', async () => {
      const data = await api('/api/experiments/brief');
      await navigator.clipboard.writeText(data.brief);
      showToast('已复制 AI 优化任务简报，可直接发给 AI');
    });

    $('scenarioCards').addEventListener('click', async (e) => {
      const card = e.target.closest('.sc-card');
      if (!card) return;
      switchTab('timeline');
      await runTimeline(card.dataset.preset);
    });

    $('expList').addEventListener('click', async (e) => {
      const btn = e.target.closest('.exp-act');
      if (!btn) return;
      const id = btn.dataset.id;
      if (btn.dataset.act === 'approve') {
        const note = window.prompt('批准晋升为新基线（可选批注）：', '审阅通过');
        if (note === null) return;
        await api(`/api/experiments/${encodeURIComponent(id)}/approve`, { note });
        await refreshExperiments();
        await runSuite(false);
        showToast('已晋升为新基线');
      } else {
        const note = window.prompt('填写驳回原因（AI 下一轮将自动遵守）：', '实战约束不满足');
        if (note === null) return;
        await api(`/api/experiments/${encodeURIComponent(id)}/reject`, { note });
        await refreshExperiments();
        showToast('已驳回并记录约束');
      }
    });

    $('btnRunTimeline').addEventListener('click', () => runTimeline());
    $('quickScenarioSelect').addEventListener('change', () => {
      const val = $('quickScenarioSelect').value;
      if (val.startsWith('timeline:')) {
        const id = val.slice('timeline:'.length);
        const tl = state.timelines.find((t) => t.id === id);
        if (tl) $('encDuration').value = Math.round(tl.durationSec);
      }
    });
    $('tlImportFormat').addEventListener('change', () => {
      const fmt = $('tlImportFormat').value;
      $('tlImportFflogsFields').classList.toggle('hidden', fmt !== 'fflogs');
      $('tlImportTextWrap').classList.toggle('hidden', fmt === 'fflogs');
    });
    $('tlImportFile').addEventListener('change', async (e) => {
      const file = e.target.files?.[0];
      if (!file) return;
      $('tlImportContent').value = await file.text();
      if (!$('tlImportId').value) $('tlImportId').value = file.name.replace(/\.[^.]+$/, '');
    });
    $('btnImportTimeline').addEventListener('click', async () => {
      const fmt = $('tlImportFormat').value;
      const durVal = $('tlImportDuration').value ? Number($('tlImportDuration').value) : null;
      const payload = {
        format: fmt,
        content: $('tlImportContent').value,
        reportCode: $('tlFflogsReport').value || null,
        fightId: $('tlFflogsFight').value ? Number($('tlFflogsFight').value) : null,
        actorId: $('tlFflogsActor').value ? Number($('tlFflogsActor').value) : null,
        apiKey: $('tlFflogsKey').value || null,
        name: $('tlImportName').value || null,
        durationOverrideSec: durVal,
        saveAsId: $('tlImportId').value || null,
      };
      const resp = await api('/api/timelines/import', payload);
      await refreshTimelines(resp.savedId);
      $('encDuration').value = Math.round(resp.summary.durationSec);
      await runTimeline(`timeline:${resp.savedId}`);
      showToast(`已导入时间轴 ${resp.savedId} (${resp.summary.durationSec}s, 上天 ${resp.summary.downtimeCount} 次)`);
    });
    $('btnPinA').addEventListener('click', () => pinSlot('A', state.currentSim));
    $('btnPinB').addEventListener('click', () => pinSlot('B', state.currentSim));
    $('btnToggleCompare').addEventListener('click', () => setCompareOpen(!state.compareOpen));
    $('btnSwapAB').addEventListener('click', () => { [state.slotA, state.slotB] = [state.slotB, state.slotA]; renderCompare(); });
    $('btnClearAB').addEventListener('click', () => { state.slotA = state.slotB = null; $('abBadge').classList.add('hidden'); renderCompare(); });

    $('zoomSlider').addEventListener('input', (e) => {
      state.zoomPxPerSec = Number(e.target.value);
      if (state.currentSim) renderGantt($('ganttCanvas'), state.currentSim, state.zoomPxPerSec);
      if (state.compareOpen) renderCompare();
    });

    let syncing = false;
    const sync = (a, b) => a.addEventListener('scroll', () => { if (syncing) return; syncing = true; b.scrollLeft = a.scrollLeft; syncing = false; });
    sync($('ganttScrollA'), $('ganttScrollB'));
    sync($('ganttScrollB'), $('ganttScrollA'));
    bindTooltip($('ganttCanvas')); bindTooltip($('ganttA')); bindTooltip($('ganttB'));

    $('btnCloneToPlanner').addEventListener('click', () => {
      if (!state.currentSim) return;
      state.plannerSteps = state.currentSim.extractedSequence.map((s) => ({ ...s }));
      state.plannerSelectedIdx = state.plannerSteps.length - 1;
      renderPlanner();
      showToast(`已导入 ${state.plannerSteps.length} 步`);
    });
    $('btnPlannerClear').addEventListener('click', () => { state.plannerSteps = []; state.plannerSelectedIdx = -1; renderPlanner(); });
    $('btnPlannerRun').addEventListener('click', () => runTimeline(null, 'sequence'));

    $('skillPalette').addEventListener('click', (e) => {
      const b = e.target.closest('.pal-btn');
      if (!b) return;
      const step = { actionId: Number(b.dataset.id), isGcd: b.dataset.gcd === 'true', isItem: b.dataset.item === 'true' };
      if (state.plannerSelectedIdx >= 0 && state.plannerSelectedIdx < state.plannerSteps.length) {
        state.plannerSteps.splice(state.plannerSelectedIdx + 1, 0, step);
        state.plannerSelectedIdx++;
      } else {
        state.plannerSteps.push(step);
        state.plannerSelectedIdx = state.plannerSteps.length - 1;
      }
      renderPlanner();
    });

    $('sequenceList').addEventListener('click', (e) => {
      const chip = e.target.closest('.seq-chip');
      if (!chip) return;
      const i = Number(chip.dataset.i);
      if (e.target.classList.contains('seq-d')) { state.plannerSteps.splice(i, 1); state.plannerSelectedIdx = Math.min(i - 1, state.plannerSteps.length - 1); }
      else if (e.target.classList.contains('seq-l') && i > 0) { [state.plannerSteps[i - 1], state.plannerSteps[i]] = [state.plannerSteps[i], state.plannerSteps[i - 1]]; state.plannerSelectedIdx = i - 1; }
      else if (e.target.classList.contains('seq-r') && i < state.plannerSteps.length - 1) { [state.plannerSteps[i + 1], state.plannerSteps[i]] = [state.plannerSteps[i], state.plannerSteps[i + 1]]; state.plannerSelectedIdx = i + 1; }
      else state.plannerSelectedIdx = i;
      renderPlanner();
    });

    $('btnRunSweep').addEventListener('click', runSweep);
    $('sweepBody').addEventListener('click', async (e) => {
      const b = e.target.closest('.sw-act');
      if (!b) return;
      const row = $('sweepBody')._rows?.[Number(b.dataset.i)];
      if (!row) return;
      const rowJob = row.job || state.job;
      const stats = { ...readStats(), skillSpeed: row.skillSpeed };
      const acr = {
        ...readAcr(),
        opener: row.opener,
        reserveOnslaught: row.reserveOnslaught,
        onslaughtReservedCharges: row.onslaughtReservedCharges,
        interveneReservedCharges: row.interveneReservedCharges,
        shadowbringerDelayAfterLivingShadowSeconds: row.shadowbringerDelaySec,
      };
      const resp = await api('/api/simulate', { job: rowJob, mode: 'acr', adapterId: state.adapterId, label: row.label, stats, encounter: buildEncounter($('quickScenarioSelect').value), acr });
      if (b.dataset.act === 'load') { state.currentSim = resp; renderTimeline(resp); switchTab('timeline'); }
      else { pinSlot(b.dataset.act, resp); switchTab('timeline'); }
    });

    $('btnRunOptimize').addEventListener('click', runOptimize);
    $('btnOptToAB').addEventListener('click', () => {
      if (!state.lastOptimize) return;
      state.slotA = state.lastOptimize.acrBaseline;
      state.slotB = state.lastOptimize.optimal;
      $('abBadge').classList.remove('hidden');
      state.currentSim = state.lastOptimize.optimal;
      renderTimeline(state.currentSim);
      switchTab('timeline');
      setCompareOpen(true);
    });
    $('btnOptToPlanner').addEventListener('click', () => {
      if (!state.lastOptimize) return;
      state.plannerSteps = state.lastOptimize.optimal.extractedSequence.map((s) => ({ ...s }));
      renderPlanner();
      $('plannerFold').open = true;
      switchTab('timeline');
      showToast('已导入理论最优到排轴器');
    });

    $('btnExtract').addEventListener('click', async () => {
      const meta = await api('/api/extract', { sqpackPath: state.meta.defaultSqpackPath });
      state.meta = meta;
      $('buildBadge').textContent = `sqpack ${meta.gameBuildVersion}`;
      showToast(`已更新 sqpack (${meta.gameBuildVersion})`);
    });

    await refreshTimelines();
    await refreshExperiments();
    await runSuite(false);
    await runTimeline('raid_3gcd');
  }

  init().catch((err) => showToast(`初始化失败: ${err.message}`, 5000));
})();
