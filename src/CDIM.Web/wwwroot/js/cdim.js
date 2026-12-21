/* CDIM — wwwroot/js/cdim.js */

// Tab bars
document.querySelectorAll('.tab-bar').forEach(bar => {
    bar.querySelectorAll('.tab').forEach(tab => {
        tab.addEventListener('click', () => {
            bar.querySelectorAll('.tab').forEach(t => t.classList.remove('active'));
            tab.classList.add('active');
            const target = tab.dataset.tab;
            if (target) {
                const panel = document.querySelector('.tab-panel[data-tab="' + target + '"]');
                document.querySelectorAll('.tab-panel').forEach(p => p.hidden = true);
                if (panel) panel.hidden = false;
            }
        });
    });
});

// Toggle switches
document.querySelectorAll('.toggle').forEach(t => {
    t.addEventListener('click', () => {
        t.classList.toggle('on');
        const field = t.dataset.field;
        if (field) {
            const hidden = document.querySelector('input[name="' + field + '"]');
            if (hidden) hidden.value = t.classList.contains('on') ? 'true' : 'false';
        }
    });
});

// Drag-drop zone
const dz = document.getElementById('dropzone');
if (dz) {
    ['dragover', 'dragenter'].forEach(e => dz.addEventListener(e, ev => {
        ev.preventDefault(); dz.classList.add('drag');
    }));
    ['dragleave', 'drop'].forEach(e => dz.addEventListener(e, ev => {
        ev.preventDefault(); dz.classList.remove('drag');
    }));
    dz.addEventListener('drop', ev => {
        const files = ev.dataTransfer.files;
        if (files.length) handleFileSelect(files[0]);
    });
}

function handleFileSelect(file) {
    const preview = document.getElementById('file-preview');
    if (preview) {
        preview.querySelector('.file-name').textContent = file.name;
        preview.querySelector('.file-meta').textContent =
            (file.size / 1024).toFixed(0) + ' KB · Just selected';
        preview.hidden = false;
    }
}

// Auto-dismiss alerts
document.querySelectorAll('.alert[data-auto-dismiss]').forEach(a => {
    setTimeout(() => a.style.display = 'none', parseInt(a.dataset.autoDismiss) || 5000);
});
