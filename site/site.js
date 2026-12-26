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
