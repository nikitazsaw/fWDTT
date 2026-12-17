'use strict';

(function () {
  const F = window.Fwdtt;

  function normalize(value) {
    return String(value || '').toLowerCase().replace(/ё/g, 'е').replace(/\s+/g, ' ').trim();
  }

  function initFaq() {
    const search = document.getElementById('faq-search');
    const category = document.getElementById('faq-category');
    const count = document.getElementById('faq-count');
    const empty = document.getElementById('faq-empty');
    const reset = document.getElementById('faq-reset');
    const list = document.getElementById('faq-list');
    if (!search || !category || !list) return;

    const items = Array.from(list.querySelectorAll('details.faq-item'));
    for (const item of items) {
      const haystack = normalize(`${item.textContent} ${item.dataset.keywords || ''}`);
      item.dataset.searchIndex = haystack;
    }

    function applyFilter() {
      const query = normalize(search.value);
      const selected = category.value || 'all';
      let visible = 0;
      for (const item of items) {
        const matchesCategory = selected === 'all' || item.dataset.category === selected;
        const matchesQuery = !query || (item.dataset.searchIndex || '').includes(query);
        const show = matchesCategory && matchesQuery;
        item.hidden = !show;
        if (show) visible += 1;
      }
      if (count) {
        count.textContent = visible === items.length
          ? `Показаны все вопросы: ${items.length}`
          : `Найдено вопросов: ${visible} из ${items.length}`;
      }
      if (empty) empty.hidden = visible > 0;
    }

    search.addEventListener('input', applyFilter);
    category.addEventListener('change', applyFilter);
    if (reset) {
      reset.addEventListener('click', () => {
        search.value = '';
        category.value = 'all';
        applyFilter();
        search.focus();
      });
    }
    applyFilter();
  }

  F.init().then(initFaq);
})();
