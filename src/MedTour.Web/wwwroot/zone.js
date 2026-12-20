// Pre-selects the visitor's own time zone where none has been saved yet.
document.querySelectorAll('select[data-detect-zone]').forEach(function (s) {
  var zone = Intl.DateTimeFormat().resolvedOptions().timeZone;
  if (!zone) return;
  if (zone === 'Asia/Calcutta') zone = 'Asia/Kolkata';
  // The server accepts any real zone, so one missing from the list is added.
  if (!Array.prototype.some.call(s.options, function (o) { return o.value === zone; })) s.add(new Option(zone, zone));
  s.value = zone;
});
