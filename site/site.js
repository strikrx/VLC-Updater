(() => {
  window.lucide?.createIcons();

  // Show the latest published version next to the title/badge.
  const versionSlot = document.getElementById("version");
  if (versionSlot) {
    fetch("https://raw.githubusercontent.com/strikrx/VLC-Updater/refs/heads/main/VERSION")
      .then(r => (r.ok ? r.text() : ""))
      .then(text => {
        const version = text.trim();
        if (/^\d+\.\d+(\.\d+)?(-r\d+)?$/.test(version)) {
          versionSlot.textContent = `. Current version ${version}`;
          versionSlot.hidden = false;
        }
      })
      .catch(() => {});
  }

  // Types out the example version diff; click it to replay.
  const build = document.querySelector(".build");
  if (build && !matchMedia("(prefers-reduced-motion: reduce)").matches) {
    if (!build.hasAttribute("aria-label")) {
      build.setAttribute("aria-label", build.textContent.replace(/\s+/g, " ").trim());
    }

    const walker = document.createTreeWalker(
      build,
      NodeFilter.SHOW_TEXT | NodeFilter.SHOW_ELEMENT,
      n => (n.nodeType === Node.TEXT_NODE || n.tagName === "BR"
        ? NodeFilter.FILTER_ACCEPT
        : NodeFilter.FILTER_SKIP)
    );

    const items = [];
    while (walker.nextNode()) items.push(walker.currentNode);

    const chars = [];
    const brEnds = new Set();
    for (const node of items) {
      if (node.nodeType === Node.ELEMENT_NODE) {
        if (chars.length) brEnds.add(chars.length - 1);
        continue;
      }
      const spans = [...node.textContent].map(c => {
        const span = document.createElement("span");
        span.className = "ch";
        span.textContent = c;
        span.setAttribute("aria-hidden", "true");
        return span;
      });
      node.replaceWith(...spans);
      chars.push(...spans);
    }

    if (chars.length) {
      let lastVisible = chars.length - 1;
      while (lastVisible >= 0 && !chars[lastVisible].textContent.trim()) lastVisible--;

      const isLineEnd = i => {
        if (i >= lastVisible || chars[i].textContent === "\n") return false;
        const next = chars[i + 1];
        return (
          brEnds.has(i) ||
          next.textContent === "\n" ||
          next.textContent === "\r" ||
          chars[i].closest("div, p, li") !== next.closest("div, p, li")
        );
      };

      let timer;
      const type = (i = 0) => {
        chars[i - 1]?.classList.remove("caret");
        if (i === chars.length) {
          chars[i - 1]?.classList.add("caret");
          return;
        }
        chars[i].classList.add("on", "caret");
        const changed = chars[i].closest("del, ins");
        const delay = isLineEnd(i) ? 700 : changed ? 320 : 85;
        timer = setTimeout(type, delay, i + 1);
      };

      const play = () => {
        clearTimeout(timer);
        chars.forEach(c => c.classList.remove("on", "caret"));
        timer = setTimeout(type, 400);
      };

      build.addEventListener("click", play);
      play();
    }
  }

  // Highlights the docs section being read.
  const navLinks = [...document.querySelectorAll("aside a")].filter(a => a.hash);
  const sections = document.querySelectorAll("section[id]");
  if (navLinks.length && sections.length) {
    const spy = new IntersectionObserver(
      entries => {
        let active;
        for (const entry of entries) {
          if (entry.isIntersecting) active = entry;
        }
        if (!active) return;
        const targetHash = `#${active.target.id}`;
        if (!navLinks.some(a => a.hash === targetHash)) return;
        navLinks.forEach(a => a.classList.toggle("current", a.hash === targetHash));
      },
      { rootMargin: "-20% 0px -70% 0px" }
    );
    sections.forEach(s => spy.observe(s));
  }

  // Point the download links straight at the newest release's files.
  // If GitHub can't be reached, links fall back to the release page.
  const download = document.getElementById("download");
  const fileLinks = [...document.querySelectorAll("[data-file]")];
  if (download || fileLinks.length) {
    (async () => {
      const CACHE_KEY = "vlc-updater-releases";
      const CACHE_TTL = 5 * 60_000;
      const REPO = "https://api.github.com/repos/strikrx/VLC-Updater";

      const readCache = () => {
        try {
          const data = JSON.parse(sessionStorage.getItem(CACHE_KEY));
          return data && Date.now() - data.ts < CACHE_TTL ? data : null;
        } catch {
          return null;
        }
      };

      const writeCache = data => {
        try {
          sessionStorage.setItem(CACHE_KEY, JSON.stringify(data));
        } catch {}
      };

      const slim = release =>
        release && {
          assets: release.assets?.map(({ name, browser_download_url }) => ({ name, browser_download_url })) ?? [],
        };

      const hasMacAssets = release =>
        release?.assets?.some(a => a.name.startsWith("VLCUpdater-macOS-"));

      const findAsset = (release, file) => {
        if (!release?.assets || !file) return undefined;
        const dash = file.indexOf("-");
        if (dash === -1) return undefined;
        const kind = file.slice(0, dash);
        const rest = file.slice(dash + 1);
        return release.assets.find(
          a => a.name.startsWith(`VLCUpdater-${kind}-`) && a.name.endsWith(`-${rest}`)
        )?.browser_download_url;
      };

      const applyLinks = (release, isMacGroup) => {
        for (const a of fileLinks) {
          const file = a.dataset.file;
          if (!file || file.startsWith("macOS-") !== isMacGroup) continue;
          const url = findAsset(release, file);
          if (url) a.href = url;
        }
      };

      const setDownloadLabel = (el, text) => {
        const walker = document.createTreeWalker(el, NodeFilter.SHOW_TEXT);
        let node;
        while ((node = walker.nextNode())) {
          if (node.textContent.trim()) {
            node.textContent = node.textContent.replace(/\S[\s\S]*\S|\S/, text);
            return;
          }
        }
        el.textContent = text;
      };

      const hintsPromise = navigator.userAgentData?.getHighEntropyValues(["architecture"]).catch(() => null);
      const isMac =
        navigator.userAgentData?.platform === "macOS" ||
        (/Macintosh/.test(navigator.userAgent) && (navigator.maxTouchPoints || 0) < 2);
      const needsMac = isMac || fileLinks.some(a => a.dataset.file?.startsWith("macOS-"));

      const cached = readCache();
      let latest = cached?.latest;
      if (!latest) {
        const res = await fetch(`${REPO}/releases/latest`).catch(() => null);
        if (!res?.ok) return;
        latest = slim(await res.json());
        if (!latest) return;
        writeCache({ ts: Date.now(), latest });
      }

      // Update Windows links immediately without waiting for macOS pagination.
      applyLinks(latest, false);

      const hints = await hintsPromise;
      const arch = hints?.architecture;
      if (download && !isMac) {
        const winFile = `Setup-${arch === "arm" ? "arm64" : "x64"}.exe`;
        download.href = findAsset(latest, winFile) ?? download.href;
      }

      if (!needsMac) return;

      // Mac is final, so later releases may be Windows only: look back for the last one with Mac files.
      let macFiles;
      if (hasMacAssets(latest)) {
        macFiles = latest;
      } else if (cached && "macFiles" in cached) {
        macFiles = cached.macFiles;
      } else {
        for (let page = 1; page <= 5 && !macFiles; page++) {
          const list = await fetch(`${REPO}/releases?per_page=100&page=${page}`)
            .then(r => (r.ok ? r.json() : []))
            .catch(() => []);
          if (!Array.isArray(list) || !list.length) break;
          const match = list.find(r => !r.draft && !r.prerelease && hasMacAssets(r));
          if (match) macFiles = slim(match);
        }
        writeCache({ ts: cached?.ts ?? Date.now(), latest, macFiles: macFiles ?? null });
      }

      if (!macFiles) return;
      applyLinks(macFiles, true);

      if (download && isMac) {
        const macFile = `macOS-${arch === "x86" ? "x86_64" : "arm64"}.dmg`;
        const macHref = findAsset(macFiles, macFile);
        if (macHref) {
          download.href = macHref;
          setDownloadLabel(download, "Download for macOS (unsupported)");
        }
      }
    })();
  }
})();
