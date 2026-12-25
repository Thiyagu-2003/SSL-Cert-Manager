(() => {
  'use strict';

  const REPO_SLUG = 'Thiyagu-2003/SSL-Cert-Manager';

  /* -------------------------------------------------------------------------
     1. Responsive Navbar (Popover when narrow, inline when wide)
     ------------------------------------------------------------------------- */
  const header = document.getElementById('site-header');
  const inner = header?.querySelector('.header-inner');
  const menu = document.getElementById('site-menu');

  if (header && inner && menu) {
    let lastWidth = 0;

    const syncNavbar = () => {
      const currentWidth = header.clientWidth;
      const isWide = header.classList.contains('is-wide');
      if (!isWide && currentWidth <= lastWidth && lastWidth > 0) return;
      lastWidth = currentWidth;

      const wasOpen = menu.matches(':popover-open');
      header.classList.add('is-measuring', 'is-wide');
      menu.removeAttribute('popover');

      const fits = inner.scrollWidth <= inner.clientWidth + 1;
      if (!fits) {
        header.classList.remove('is-wide');
        menu.setAttribute('popover', 'auto');
        if (wasOpen && typeof menu.showPopover === 'function') {
          try { menu.showPopover(); } catch { /* ignore if unsupported */ }
        }
      }

      requestAnimationFrame(() => header.classList.remove('is-measuring'));
    };

    const ro = new ResizeObserver(syncNavbar);
    ro.observe(header);
    ro.observe(menu);
    document.fonts?.ready.then(syncNavbar);
    syncNavbar();

    // Sync aria-expanded with native popover toggle state
    const menuBtn = header.querySelector('.menu-button');
    if (menuBtn) {
      menu.addEventListener('toggle', (e) => {
        menuBtn.setAttribute('aria-expanded', String(e.newState === 'open'));
      });
    }

    // Close mobile popover when jumping to an in-page section
    menu.addEventListener('click', (e) => {
      const link = e.target.closest('a[href^="#"]');
      if (link && menu.hasAttribute('popover') && menu.matches(':popover-open')) {
        menu.hidePopover();
      }
    });
  }

  /* -------------------------------------------------------------------------
     2. Accessible Tabs (Desktop Preview & Quick Start)
     ------------------------------------------------------------------------- */
  function initTabGroup(tablistSelector) {
    const tablists = document.querySelectorAll(tablistSelector);
    tablists.forEach((tablist) => {
      const tabs = Array.from(tablist.querySelectorAll('[role="tab"]'));
      const isVertical = tablist.getAttribute('aria-orientation') === 'vertical';
      const panelMap = new Map();

      tabs.forEach((tab) => {
        const panel = document.querySelector(`[role="tabpanel"][aria-labelledby="${tab.id}"]`);
        if (panel) panelMap.set(tab, panel);
      });

      const activate = (selected, moveFocus = false) => {
        tabs.forEach((tab) => {
          const active = tab === selected;
          tab.setAttribute('aria-selected', String(active));
          tab.tabIndex = active ? 0 : -1;
          const panel = panelMap.get(tab);
          if (panel) {
            if (active) {
              panel.hidden = false;
            } else {
              panel.hidden = 'until-found';
            }
          }
        });
        if (moveFocus) {
          selected.focus();
          selected.scrollIntoView({ block: 'nearest', inline: 'nearest' });
        }
      };

      tabs.forEach((tab, idx) => {
        tab.addEventListener('click', () => activate(tab));
        tab.addEventListener('keydown', (e) => {
          const prevKey = isVertical ? 'ArrowUp' : 'ArrowLeft';
          const nextKey = isVertical ? 'ArrowDown' : 'ArrowRight';
          let targetIdx = null;
          if (e.key === nextKey) targetIdx = (idx + 1) % tabs.length;
          else if (e.key === prevKey) targetIdx = (idx - 1 + tabs.length) % tabs.length;
          else if (e.key === 'Home') targetIdx = 0;
          else if (e.key === 'End') targetIdx = tabs.length - 1;
          if (targetIdx !== null) {
            e.preventDefault();
            activate(tabs[targetIdx], true);
          }
        });

        const panel = panelMap.get(tab);
        panel?.addEventListener('beforematch', () => activate(tab));
      });
    });
  }

  initTabGroup('.preview-tablist');
  initTabGroup('.qs-tablist');

  /* -------------------------------------------------------------------------
     3. Copy Button (Invoker Commands + click fallback + VoiceOver safe)
     ------------------------------------------------------------------------- */
  const copyTimers = new WeakMap();
  let lastAnnouncement = '';

  function legacyCopy(text) {
    const previousFocus = document.activeElement;
    const field = Object.assign(document.createElement('textarea'), { value: text });
    field.setAttribute('readonly', '');
    field.style.cssText = 'position:fixed;inset-block-start:0;opacity:0';
    document.body.append(field);
    field.select();
    try {
      return document.execCommand('copy');
    } finally {
      field.remove();
      previousFocus?.focus({ preventScroll: true });
    }
  }

  function reportCopy(button, ok) {
    const tip = button.nextElementSibling;
    clearTimeout(copyTimers.get(button));
    button.removeAttribute('data-copied');
    button.removeAttribute('data-failed');

    let message = ok ? 'Copied' : 'Copy failed';
    if (message === lastAnnouncement) message += '\u00A0';
    lastAnnouncement = message;

    if (tip) tip.textContent = '';
    void button.offsetWidth;
    button.setAttribute(ok ? 'data-copied' : 'data-failed', '');
    requestAnimationFrame(() => { if (tip) tip.textContent = message; });

    copyTimers.set(button, setTimeout(() => {
      button.removeAttribute('data-copied');
      button.removeAttribute('data-failed');
      if (tip) tip.textContent = '';
    }, 2000));
  }

  async function runCopy(button, target) {
    const text = target.matches('input, textarea') ? target.value : target.innerText.trim();
    if (!text) return;
    try {
      await navigator.clipboard.writeText(text);
      reportCopy(button, true);
    } catch {
      reportCopy(button, legacyCopy(text));
    }
  }

  if ('CommandEvent' in window) {
    document.addEventListener('command', (event) => {
      if (event.command === '--copy') runCopy(event.source, event.target);
    }, true);
  } else {
    document.addEventListener('click', (event) => {
      if (event.defaultPrevented) return;
      const button = event.target.closest('button[command="--copy"]');
      if (!button) return;
      const target = document.getElementById(button.getAttribute('commandfor'));
      if (target) runCopy(button, target);
    });
  }

  /* -------------------------------------------------------------------------
     4. Interactive 90-Day ACME ARI Lifecycle Scrubber
     ------------------------------------------------------------------------- */
  const slider = document.getElementById('ari-slider');
  const marker = document.getElementById('ari-marker');
  const readout = document.getElementById('ari-day-readout');
  const detail = document.getElementById('ari-detail');

  if (slider && marker && readout && detail) {
    const updateAri = () => {
      const day = Number(slider.value);
      const pct = (day / 90) * 100;
      marker.style.setProperty('--marker-pct', `${pct}%`);

      let phase = 'active';
      let label = 'Active & Healthy';
      let desc = 'Standard operating window with full cryptographic validity. CertFlow continuously polls ACME ARI in case the CA recommends an early renewal.';

      if (day >= 87) {
        phase = 'critical';
        label = 'Critical Phase';
        desc = 'Less than 3 days remaining before expiration. CertFlow escalates critical notifications across all enabled webhooks, email relays, and Windows Event Log.';
      } else if (day >= 76) {
        phase = 'warning';
        label = 'Warning Window';
        desc = 'Under 14 days remaining. High-visibility advance alerts trigger at configured thresholds (14d, 7d, 3d, 1d) while automated retry loops prioritize renewal.';
      } else if (day >= 60) {
        phase = 'ari';
        label = 'ARI Window';
        desc = 'Optimal autonomous renewal window recommended by the CA via RFC 8737 ARI. CertFlow acquires a distributed SQLite lease lock, renews seamlessly, verifies the IIS binding, and dispatches success alerts.';
      }

      readout.dataset.phase = phase;
      readout.textContent = `Day ${day} · ${label}`;
      detail.textContent = desc;
    };

    slider.addEventListener('input', updateAri);
    updateAri();
  }

  /* -------------------------------------------------------------------------
     5. Scroll Reveal Fallback (when scroll-driven animations unsupported)
     ------------------------------------------------------------------------- */
  const supportsScrollTimeline = CSS.supports('(animation-timeline: view()) and (animation-range: entry)');
  const prefersMotion = matchMedia('(prefers-reduced-motion: no-preference)').matches;

  if (!supportsScrollTimeline && prefersMotion && 'IntersectionObserver' in window) {
    const reveals = document.querySelectorAll('.reveal');
    reveals.forEach((el) => el.classList.add('reveal-fallback'));

    const io = new IntersectionObserver((entries, observer) => {
      for (const entry of entries) {
        if (entry.isIntersecting) {
          entry.target.classList.add('is-visible');
          observer.unobserve(entry.target);
        }
      }
    }, { threshold: 0.12 });

    reveals.forEach((el) => io.observe(el));
  }

  /* -------------------------------------------------------------------------
     6. Live GitHub Repository & Release Telemetry (non-blocking enhancement)
     ------------------------------------------------------------------------- */
  async function hydrateGitHubData() {
    try {
      const [repoRes, relRes] = await Promise.all([
        fetch(`https://api.github.com/repos/${REPO_SLUG}`, { headers: { Accept: 'application/vnd.github+json' } }),
        fetch(`https://api.github.com/repos/${REPO_SLUG}/releases?per_page=10`, { headers: { Accept: 'application/vnd.github+json' } }),
      ]);

      if (repoRes.ok) {
        const repo = await repoRes.json();
        const starEl = document.getElementById('nav-stars');
        if (starEl && typeof repo.stargazers_count === 'number' && repo.stargazers_count > 0) {
          starEl.textContent = String(repo.stargazers_count);
          starEl.hidden = false;
        }
      }

      if (relRes.ok) {
        const releases = await relRes.json();
        if (Array.isArray(releases) && releases.length > 0) {
          let totalDownloads = 0;
          releases.forEach((rel) => {
            (rel.assets || []).forEach((asset) => {
              if (asset.name === 'CertFlow.exe') totalDownloads += asset.download_count || 0;
            });
          });

          if (totalDownloads > 0) {
            const countWrap = document.getElementById('download-count-item');
            const countEl = document.getElementById('total-downloads');
            if (countWrap && countEl) {
              countEl.textContent = totalDownloads.toLocaleString();
              countWrap.hidden = false;
            }
          }

          const latest = releases.find((r) => !r.draft && !r.prerelease) || releases[0];
          const exeAsset = (latest.assets || []).find((a) => a.name === 'CertFlow.exe');
          if (latest?.tag_name) {
            document.querySelectorAll('[data-latest-version]').forEach((el) => {
              el.textContent = latest.tag_name;
            });
          }
          if (exeAsset?.browser_download_url) {
            document.querySelectorAll('[data-latest-download]').forEach((el) => {
              el.setAttribute('href', exeAsset.browser_download_url);
            });
          }
        }
      }
    } catch {
      // Offline or API rate-limited: baked-in verified release data remains intact.
    }
  }

  hydrateGitHubData();
})();
