(function () {
  "use strict";

  const SHOTS = {
    library: {
      src: "assets/screenshots/library.png",
      alt: "Tally Games Library Cover Grid",
      title: "Tally — Library & Favorites",
      caption: "Cover Grid or Compact List, offline-aware playtimes, pinned favorites, and one-click idle toggles."
    },
    achievements: {
      src: "assets/screenshots/achievements.png",
      alt: "Tally Achievements, Select Mode & Timed Drip Unlocker",
      title: "Tally — Achievements & Select Mode",
      caption: "Multi-select tickboxes, explicit Commit staging, JSON Backup/Restore, and randomized Timed Drip unlocking."
    },
    idler: {
      src: "assets/screenshots/idler.png",
      alt: "Tally Side-by-Side Multi-Game Idler & Presets",
      title: "Tally — Multi-Game Idler",
      caption: "Up to 32 isolated concurrent sessions with live timers, custom auto-stop, and 1-click Saved Presets."
    },
    settings: {
      src: "assets/screenshots/settings.png",
      alt: "Tally Obsidian Glass Settings Drawer",
      title: "Tally — Settings & Low-RAM Mode",
      caption: "5 live accent presets, Low-RAM & Lite Mode, system tray policy, and SHA-256 verified auto-updates."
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
      url: "https://github.com/efeartn/Tally/releases/latest/download/Tally-macOS-arm64.dmg",
      verifyCmd: "shasum -a 256 Tally-macOS-arm64.dmg"
    },
    linux: {
      label: "Download for Linux",
      url: "https://github.com/efeartn/Tally/releases/latest/download/Tally-Linux-x64.AppImage",
      verifyCmd: "sha256sum Tally-Linux-x64.AppImage"
    }
  };

  function detectOs() {
    const platformHint = (navigator.userAgentData && navigator.userAgentData.platform) || navigator.platform || "";
    const ua = (platformHint + " " + (navigator.userAgent || "")).toLowerCase();
    if (ua.includes("mac")) return "macos";
    if (ua.includes("linux") && !ua.includes("android")) return "linux";
    return "windows";
  }

  // Showcase tab switcher
  const shotTabs = document.querySelectorAll("[data-shot]");
  const shotImg = document.getElementById("showcase-img");
  const shotTitle = document.getElementById("bezel-title");
  const shotCaption = document.getElementById("showcase-caption");

  shotTabs.forEach((btn) => {
    btn.addEventListener("click", () => {
      const key = btn.getAttribute("data-shot");
      const data = SHOTS[key];
      if (!data) return;

      shotTabs.forEach((tab) => {
        const active = tab === btn;
        tab.classList.toggle("is-active", active);
        tab.setAttribute("aria-selected", active ? "true" : "false");
      });

      if (shotImg) {
        shotImg.src = data.src;
        shotImg.alt = data.alt;
      }
      if (shotTitle) shotTitle.textContent = data.title;
      if (shotCaption) shotCaption.textContent = data.caption;
    });
  });

  // OS downloads tab switcher + verify command sync
  const osTabs = document.querySelectorAll("[data-os]");
  const osPanels = document.querySelectorAll("[data-os-panel]");
  const verifyCmdEl = document.getElementById("verify-cmd");
  const primaryBtn = document.getElementById("primary-download-btn");
  const primaryLabel = document.getElementById("primary-download-label");

  function selectOs(os) {
    const cfg = OS_CONFIG[os] || OS_CONFIG.windows;
    osTabs.forEach((tab) => {
      const active = tab.getAttribute("data-os") === os;
      tab.classList.toggle("is-active", active);
      tab.setAttribute("aria-selected", active ? "true" : "false");
    });
    osPanels.forEach((panel) => {
      const match = panel.getAttribute("data-os-panel") === os;
      panel.hidden = !match;
      panel.classList.toggle("is-active", match);
    });
    if (verifyCmdEl) verifyCmdEl.textContent = cfg.verifyCmd;
  }

  const detectedOs = detectOs();
  const initialCfg = OS_CONFIG[detectedOs];
  if (primaryBtn && initialCfg) primaryBtn.href = initialCfg.url;
  if (primaryLabel && initialCfg) primaryLabel.textContent = initialCfg.label;
  selectOs(detectedOs);

  osTabs.forEach((btn) => {
    btn.addEventListener("click", () => selectOs(btn.getAttribute("data-os")));
  });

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
        copyBtn.textContent = "Select & Copy";
        setTimeout(() => {
          copyBtn.textContent = "Copy";
        }, 1600);
      }
    });
  }

  // Hydrate latest release tag gently (falls back silently to v0.5.2 if offline/rate-limited)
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
