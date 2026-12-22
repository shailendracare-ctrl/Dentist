// Asks before sending a form whose button carries data-confirm. Kept in a file: the site allows no inline script.
document.addEventListener('submit', (event) => {
  const question = event.submitter?.dataset.confirm;
  if (question && !window.confirm(question)) event.preventDefault();
});
