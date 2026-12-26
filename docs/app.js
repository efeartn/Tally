(function () {
  "use strict";

  const SHOTS = {
    library: {
      title: "Library",
      src: "assets/screenshots/library.png",
      alt: "Tally Games Library Cover Grid",
      caption: "Pin favorites, check playtime, and start or stop idling from the cover grid."
    },
    achievements: {
      title: "Manager",
      src: "assets/screenshots/achievements.png",
      alt: "Tally Achievements, Select Mode & Timed Drip Unlocker",
      caption: "Sort by status or title, filter pending edits, invert selections, and review changes before committing."
    },
    idler: {
      title: "Idler",
      src: "assets/screenshots/idler.png",
      alt: "Tally Side-by-Side Multi-Game Idler & Presets",
      caption: "Use Select All to fill remaining slots (up to 32 active sessions) and extend timers by +30m."
    },
    settings: {
      title: "Settings",
      src: "assets/screenshots/settings.png",
      alt: "Tally settings and Low-RAM toggle",
      caption: "Enable Low-RAM Mode, check artwork disk usage, clear either cache, or open the app data folder."
    }
  };
  const SHOT_KEYS = Object.keys(SHOTS);

  const OS_CONFIG = {
    windows: {
      label: "Download for Windows",
      url: "https://github.com/efeartn/Tally/releases/latest/download/Tally-Setup-win-x64.exe",
      defaultFile: "Tally-Setup-win-x64.exe",
      verify: file => "Get-FileHash .\\" + file + " -Algorithm SHA256"
    },
    macos: {
      label: "Download for macOS",
      defaultFile: "Tally-macOS-arm64.dmg",
      verify: file => "shasum -a 256 " + file
    },
    linux: {
      label: "Download for Linux",
      defaultFile: /aarch64|arm64/i.test(navigator.userAgent + " " + (navigator.platform || ""))
        ? "Tally-Linux-arm64.tar.gz"
        : "Tally-Linux-x64.AppImage",
      verify: file => "sha256sum " + file
    }
  };

  function detectOs() {
    const platform = navigator.userAgentData?.platform || navigator.platform || "";
    const ua = navigator.userAgent;
    if (/Android|iPhone|iPad|iPod|CrOS/i.test(ua) ||
        (/Mac/i.test(platform) && /Mobile/i.test(ua))) return null;
    if (/Mac/i.test(platform)) return "macos";
    if (/Linux/i.test(platform)) return "linux";
    if (/Win/i.test(platform)) return "windows";
    return null;
  }

  // Keep focus, the accessible panel name and the displayed tab in sync.
  function setupTabs(selector, initial, getPanel, show) {
    const tabs = Array.from(document.querySelectorAll(selector));
    function select(current) {
      tabs.forEach(tab => {
        tab.tabIndex = tab === current ? 0 : -1;
        tab.setAttribute("aria-selected", String(tab === current));
      });
      getPanel(current).setAttribute("aria-labelledby", current.id);
      show(current);
    }

    tabs.forEach((tab, index) => {
      tab.id = "tab-" + (tab.dataset.shot || tab.dataset.os);
      const panel = getPanel(tab);
      panel.id ||= "panel-" + tab.dataset.os;
      panel.setAttribute("role", "tabpanel");
      tab.setAttribute("aria-controls", panel.id);
      tab.addEventListener("click", () => select(tab));
      tab.addEventListener("keydown", event => {
        const target = {
          ArrowLeft: (index + tabs.length - 1) % tabs.length,
          ArrowRight: (index + 1) % tabs.length,
          Home: 0,
          End: tabs.length - 1
        }[event.key];
        if (target === undefined) return;
        event.preventDefault();
        tabs[target].focus();
        select(tabs[target]);
      });
    });
    select(initial || tabs[0]);
  }

  let activeShotKey = "library";
  const image = document.getElementById("showcase-img");
  const fullShotLink = document.getElementById("full-shot");
  setupTabs("[data-shot]", null, () => document.getElementById("showcase-panel"), tab => {
    activeShotKey = tab.dataset.shot;
    const shot = SHOTS[activeShotKey];
    image.src = shot.src;
    image.alt = shot.alt;
    fullShotLink.href = shot.src;
    document.getElementById("showcase-caption").textContent = shot.caption;
  });

  // Preload inactive screenshots when the browser is idle so tab switching is instant.
  const preloadShots = () => {
    SHOT_KEYS.forEach(key => {
      if (key === activeShotKey) return;
      const pre = new Image();
      pre.src = SHOTS[key].src;
    });
  };
  if (typeof window.requestIdleCallback === "function") {
    window.addEventListener("load", () => window.requestIdleCallback(preloadShots, { timeout: 1500 }), { once: true });
  } else {
    window.addEventListener("load", () => setTimeout(preloadShots, 900), { once: true });
  }

  // Screenshot lightbox using native <dialog>
  const lightbox = document.getElementById("lightbox");
  if (lightbox && typeof lightbox.showModal === "function") {
    const lbImg = document.getElementById("lightbox-img");
    const lbTitle = document.getElementById("lightbox-title");
    const lbCaption = document.getElementById("lightbox-caption");
    const lbOpen = document.getElementById("lightbox-open");

    const showInLightbox = key => {
      activeShotKey = key;
      const shot = SHOTS[key];
      lbImg.src = shot.src;
      lbImg.alt = shot.alt;
      lbTitle.textContent = shot.title;
      lbCaption.textContent = shot.caption;
      lbOpen.href = shot.src;
    };

    const stepLightbox = delta => {
      const idx = SHOT_KEYS.indexOf(activeShotKey);
      const nextKey = SHOT_KEYS[(idx + delta + SHOT_KEYS.length) % SHOT_KEYS.length];
      showInLightbox(nextKey);
      const tab = document.querySelector('[data-shot="' + nextKey + '"]');
      if (tab) tab.click();
    };

    fullShotLink.addEventListener("click", event => {
      event.preventDefault();
      showInLightbox(activeShotKey);
      lightbox.showModal();
    });
    document.getElementById("lightbox-close").addEventListener("click", () => lightbox.close());
    document.getElementById("lightbox-prev").addEventListener("click", () => stepLightbox(-1));
    document.getElementById("lightbox-next").addEventListener("click", () => stepLightbox(1));
    lightbox.addEventListener("click", event => {
      if (event.target === lightbox) lightbox.close();
    });
    lightbox.addEventListener("keydown", event => {
      if (event.key === "ArrowLeft") {
        event.preventDefault();
        stepLightbox(-1);
      } else if (event.key === "ArrowRight") {
        event.preventDefault();
        stepLightbox(1);
      }
    });
    lightbox.addEventListener("close", () => fullShotLink.focus());
  }

  const os = detectOs();
  const verifyCmdEl = document.getElementById("verify-cmd");
  const panels = Array.from(document.querySelectorAll("[data-os-panel]"));
  const dlCards = Array.from(document.querySelectorAll(".dl-card"));
  const panelFor = tab => panels.find(panel => panel.dataset.osPanel === tab.dataset.os);
  const selectPackageCard = (osKey, file) => {
    const config = OS_CONFIG[osKey];
    verifyCmdEl.textContent = config.verify(file);
    dlCards.forEach(card => {
      card.classList.toggle("selected", card.dataset.file === file);
    });
  };
  setupTabs("[data-os]", document.querySelector('[data-os="' + os + '"]'), panelFor, tab => {
    const osKey = tab.dataset.os;
    panels.forEach(panel => { panel.hidden = panel !== panelFor(tab); });
    selectPackageCard(osKey, OS_CONFIG[osKey].defaultFile);
  });
  dlCards.forEach(card => {
    const panel = card.closest("[data-os-panel]");
    if (!panel || !card.dataset.file) return;
    const osKey = panel.dataset.osPanel;
    const sync = () => selectPackageCard(osKey, card.dataset.file);
    card.addEventListener("click", sync);
    card.addEventListener("focus", sync);
  });

  // A Mac's CPU and Steam architecture cannot be inferred from its browser alone.
  if (os) {
    const primary = document.getElementById("primary-download-btn");
    primary.href = OS_CONFIG[os].url || "#downloads";
    if (!OS_CONFIG[os].url) {
      primary.addEventListener("click", () => document.getElementById("tab-" + os).click());
    }
    document.getElementById("primary-download-label").textContent = OS_CONFIG[os].label;
  }

  // Copy checksum verification command
  const copyBtn = document.getElementById("copy-verify-btn");
  if (copyBtn && verifyCmdEl) {
    copyBtn.addEventListener("click", async () => {
      const text = verifyCmdEl.textContent || "";
      try {
        await navigator.clipboard.writeText(text);
        copyBtn.textContent = "Copied!";
        setTimeout(() => {
          copyBtn.textContent = "Copy";
        }, 1600);
      } catch {
        const selection = window.getSelection();
        selection.selectAllChildren(verifyCmdEl);
        copyBtn.textContent = "Selected";
        setTimeout(() => {
          copyBtn.textContent = "Copy";
        }, 1600);
      }
    });
  }

  // Keep the fallback version from index.html if GitHub is offline or rate-limited.
  const versionEl = document.getElementById("release-version");
  const releaseLinkEl = document.getElementById("release-link");
  const formatBytes = bytes => {
    if (!Number.isFinite(bytes) || bytes <= 0) return "";
    const mb = bytes / (1024 * 1024);
    return mb >= 100 ? Math.round(mb) + " MB" : mb.toFixed(1) + " MB";
  };
  if (versionEl && typeof fetch === "function") {
    fetch("https://api.github.com/repos/efeartn/Tally/releases/latest", {
      headers: { Accept: "application/vnd.github+json" }
    })
      .then((res) => (res.ok ? res.json() : null))
      .then((data) => {
        if (!data) return;
        if (typeof data.tag_name === "string" && data.tag_name.startsWith("v")) {
          versionEl.textContent = data.tag_name;
        }
        if (releaseLinkEl && typeof data.html_url === "string" &&
            data.html_url.startsWith("https://github.com/efeartn/Tally/releases/")) {
          releaseLinkEl.href = data.html_url;
        }
        if (Array.isArray(data.assets)) {
          const sizes = new Map();
          data.assets.forEach(asset => {
            if (asset && typeof asset.name === "string" && Number.isFinite(asset.size)) {
              sizes.set(asset.name, formatBytes(asset.size));
            }
          });
          dlCards.forEach(card => {
            const sizeEl = card.querySelector(".dl-size");
            const label = sizes.get(card.dataset.file);
            if (sizeEl && label) sizeEl.textContent = label;
          });
        }
      })
      .catch(() => {});
  }
})();
