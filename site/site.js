window.lucide?.createIcons();
const slot = document.getElementById("version");
if (slot) fetch("https://raw.githubusercontent.com/strikrx/VLC-Updater/refs/heads/main/VERSION")
  .then(r => r.ok ? r.text() : "")
  .then(t => {
    const v = t.trim();
    if (/^\d+\.\d+(\.\d+)?(-r\d+)?$/.test(v)) { slot.textContent = `. Current version ${v}`; slot.hidden = false; }
  })
  .catch(() => {});

// Types out the example version diff; click it to replay.
const build = document.querySelector(".build");
if (build && !matchMedia("(prefers-reduced-motion: reduce)").matches) {
  const walker = document.createTreeWalker(build, NodeFilter.SHOW_TEXT);
  const nodes = [];
  while (walker.nextNode()) nodes.push(walker.currentNode);
  const chars = nodes.flatMap(node => {
    const spans = [...node.textContent].map(c =>
      Object.assign(document.createElement("span"), { className: "ch", textContent: c }));
    node.replaceWith(...spans);
    return spans;
  });
  let timer;
  const type = (i = 0) => {
    chars[i - 1]?.classList.remove("caret");
    if (i === chars.length) return chars[i - 1].classList.add("caret");
    chars[i].classList.add("on", "caret");
    const changed = chars[i].closest("del, ins");
    const lineEnd = i === 12; // last character of the old build
    timer = setTimeout(type, lineEnd ? 700 : changed ? 320 : 85, i + 1);
  };
  const play = () => {
    clearTimeout(timer);
    chars.forEach(c => c.classList.remove("on", "caret"));
    timer = setTimeout(type, 400);
  };
  build.addEventListener("click", play);
  play();
}

// Highlights the docs section being read.
const links = document.querySelectorAll("aside a");
if (links.length) {
  const spy = new IntersectionObserver(entries => entries.forEach(e => {
    if (e.isIntersecting) links.forEach(a => a.classList.toggle("current", a.hash === "#" + e.target.id));
  }), { rootMargin: "-20% 0px -70% 0px" });
  document.querySelectorAll("section[id]").forEach(s => spy.observe(s));
}

// Point the download links straight at the newest release's files. If GitHub can't be asked, they open the release page.
const download = document.getElementById("download");
if (download) fetch("https://api.github.com/repos/strikrx/VLC-Updater/releases/latest")
  .then(r => r.ok ? r.json() : null)
  .then(async release => {
    if (!release) return;
    // File names are VLCUpdater-<Setup|Portable>-<version>-<arch>.<exe|zip>
    const find = file => {
      const [kind, rest] = file.split("-");
      return (kind === "macOS" ? macFiles : release)?.assets.find(a => a.name.startsWith(`VLCUpdater-${kind}-`) && a.name.endsWith(`-${rest}`))?.browser_download_url;
    };
    // Mac is final, so later releases may be Windows only: look back for the last one with Mac files.
    let macFiles = release;
    for (let page = 1; page <= 5 && !macFiles?.assets.some(a => a.name.startsWith("VLCUpdater-macOS-")); page++) {
      const list = await fetch(`https://api.github.com/repos/strikrx/VLC-Updater/releases?per_page=100&page=${page}`)
        .then(r => r.ok ? r.json() : []);
      if (!list.length) break;
      macFiles = list.find(r => !r.draft && !r.prerelease && r.assets.some(a => a.name.startsWith("VLCUpdater-macOS-")));
    }
    document.querySelectorAll("[data-file]").forEach(a => a.href = find(a.dataset.file) ?? a.href);
    const hints = await navigator.userAgentData?.getHighEntropyValues(["architecture"]).catch(() => null);
    const mac = /Macintosh/.test(navigator.userAgent) && navigator.maxTouchPoints < 2;
    if (mac) download.lastChild.textContent = "Download for macOS (unsupported)";
    // Browsers that don't say which chip a Mac has get the Apple Silicon build.
    const file = mac ? `macOS-${hints?.architecture === "x86" ? "x86_64" : "arm64"}.dmg`
      : hints?.architecture === "arm" ? "Setup-arm64.exe" : "Setup-x64.exe";
    download.href = find(file) ?? download.href;
  })
  .catch(() => {});
