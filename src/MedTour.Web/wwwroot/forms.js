// Form editor: shows only the fields the chosen type needs, and draws what the patient will see.
for (const form of document.querySelectorAll('form')) {
  const kind = form.querySelector('select[name=kind]');
  if (!kind) continue;
  const field = (name) => form.querySelector(`[name=${name}]`);
  const preview = form.querySelector('.preview');
  const make = (tag, text) => {
    const element = document.createElement(tag);
    if (text) element.textContent = text;
    return element;
  };
  const list = (choices) => {
    const select = make('select');
    for (const choice of ['Choose', ...choices]) select.append(make('option', choice));
    return select;
  };

  const draw = () => {
    const type = kind.value;
    for (const part of form.querySelectorAll('[data-for]')) {
      const shown = part.dataset.for.split(' ').includes(type);
      part.hidden = !shown;
      for (const input of part.querySelectorAll('input, textarea')) input.disabled = !shown;
    }
    form.querySelector('[data-wording]').textContent =
      type === 'Information' ? 'Information for the patient' : type === 'File' ? 'Which file do you need?' : 'Question';

    const text = field('text').value.trim();
    const box = form.querySelector('[data-preview]');
    preview.hidden = !text;
    box.replaceChildren();
    if (type === 'Information') {
      box.append(make('p', text));
      const chosen = field('file').files[0]?.name;
      const kept = field('removeFile')?.checked ? '' : form.querySelector('[data-file]')?.textContent;
      if (chosen || kept) box.append(make('p', 'File to open: ' + (chosen || kept)));
      return;
    }
    const label = make('label', text + (field('required').checked ? '' : ' (optional)'));
    let answer;
    if (type === 'Choice') answer = list(field('options').value.split('\n').map((c) => c.trim()).filter(Boolean));
    else if (type === 'YesNo') answer = list(['Yes', 'No']);
    else if (type === 'LongText') answer = make('textarea');
    else {
      answer = make('input');
      if (type === 'File') answer.type = 'file';
    }
    label.append(answer);
    box.append(label);
  };

  form.addEventListener('input', draw);
  form.addEventListener('change', draw);
  draw();
}
