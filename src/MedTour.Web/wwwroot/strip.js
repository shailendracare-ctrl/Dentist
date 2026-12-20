// Keeps a row of cards moving. It pauses under the pointer, on touch or keyboard focus,
// and stays still for visitors who ask their device for less motion.
(() => {
  const strip = document.querySelector('.strip');
  if (!strip || matchMedia('(prefers-reduced-motion: reduce)').matches) return;
  if (strip.scrollWidth <= strip.clientWidth + 1) return;

  // A second copy lets the row loop without a jump. Screen readers hear the cards once.
  const cards = [...strip.children];
  for (const card of cards) {
    const copy = card.cloneNode(true);
    copy.setAttribute('aria-hidden', 'true');
    strip.append(copy);
  }

  const speed = 30; // pixels per second
  let position = strip.scrollLeft, last = null, hover = false, focus = false;
  strip.addEventListener('pointerenter', () => hover = true);
  strip.addEventListener('pointerleave', () => hover = false);
  strip.addEventListener('focusin', () => focus = true);
  strip.addEventListener('focusout', () => focus = false);

  const step = now => {
    const loop = strip.children[cards.length].offsetLeft - strip.children[0].offsetLeft;
    if (hover || focus) position = strip.scrollLeft; // the visitor may scroll by hand meanwhile
    else if (last !== null) strip.scrollLeft = position = (position + speed * Math.min(now - last, 100) / 1000) % loop;
    last = now;
    requestAnimationFrame(step);
  };
  requestAnimationFrame(step);
})();
