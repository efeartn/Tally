(function () {
  "use strict";

  const SHOTS = {
    library: {
      src: "assets/screenshots/library.png",
      alt: "Tally Games Library Cover Grid",
      caption: "Pin favorites, check playtime, and start or stop idling from the cover grid."
    },
    achievements: {
      src: "assets/screenshots/achievements.png",
      alt: "Tally Achievements, Select Mode & Timed Drip Unlocker",
      caption: "Sort by unlock status or title, filter the list, and review selected achievements before committing."
    },
    idler: {
      src: "assets/screenshots/idler.png",
      alt: "Tally Side-by-Side Multi-Game Idler & Presets",
      caption: "Use Select All to fill the remaining slots with matching games, up to 32 active sessions."
    },
    settings: {
      src: "assets/screenshots/settings.png",
      alt: "Tally settings and Low-RAM toggle",
      caption: "Enable Low-RAM Mode, check artwork disk usage, clear either cache, or open the app data folder."
    }
  };

  const OS_CONFIG = {
    windows: {
      label: "Download for Windows",
      url: "https://github.com/efeartn/Tally/releases/latest/download/Tally-Setup-win-x64.exe",
      verifyCmd: "Get-FileHash .\\Tally-Setup-win-x64.exe -Algorithm SHA256"
    },
    macos: {
      label: "Download for macOS",
      verifyCmd: "shasum -a 256 Tally-macOS-arm64.dmg"
    },
    linux: {
      label: "Download for Linux",
      verifyCmd: "sha256sum Tally-Linux-x64.AppImage"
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

  const image = document.getElementById("showcase-img");
  setupTabs("[data-shot]", null, () => document.getElementById("showcase-panel"), tab => {
    const shot = SHOTS[tab.dataset.shot];
    image.src = shot.src;
    image.alt = shot.alt;
    document.getElementById("full-shot").href = shot.src;
    document.getElementById("showcase-caption").textContent = shot.caption;
  });

  const os = detectOs();
  const verifyCmdEl = document.getElementById("verify-cmd");
  const panels = Array.from(document.querySelectorAll("[data-os-panel]"));
  const panelFor = tab => panels.find(panel => panel.dataset.osPanel === tab.dataset.os);
  setupTabs("[data-os]", document.querySelector('[data-os="' + os + '"]'), panelFor, tab => {
    const config = OS_CONFIG[tab.dataset.os];
    panels.forEach(panel => { panel.hidden = panel !== panelFor(tab); });
    verifyCmdEl.textContent = config.verifyCmd;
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

  // Keep the version from index.html if GitHub is offline or rate-limited.
  const versionEl = document.getElementById("release-version");
  if (versionEl && typeof fetch === "function") {
    fetch("https://api.github.com/repos/efeartn/Tally/releases/latest", {
      headers: { Accept: "application/vnd.github+json" }
    })
      .then((res) => (res.ok ? res.json() : null))
      .then((data) => {
        if (data && typeof data.tag_name === "string" && data.tag_name.startsWith("v")) {
          versionEl.textContent = data.tag_name;
        }
      })
      .catch(() => {});
  }
})();
