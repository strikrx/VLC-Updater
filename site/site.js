window.lucide?.createIcons();
const slot = document.getElementById("version");
if (slot) fetch("https://raw.githubusercontent.com/strikrx/VLC-Updater/refs/heads/main/VERSION")
  .then(r => r.ok ? r.text() : "")
  .then(t => {
    const v = t.trim();
    if (/^\d+\.\d+(\.\d+)?(-r\d+)?$/.test(v)) { slot.textContent = `. Current version ${v}`; slot.hidden = false; }
  })
  .catch(() => {});
