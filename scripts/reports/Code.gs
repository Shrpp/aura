/**
 * Receives the problem reports of Aura and sends them by email to the owner of this script.
 * It runs in Google Apps Script, so Aura needs no password. See docs/reports.md.
 */
const FIRST_LINE = 'Aura report';
const MAX_LENGTH = 6000;
// The address is public. This stops anyone from filling the inbox.
const MAX_PER_DAY = 40;

function doPost(request) {
  const text = String(request?.postData?.contents ?? '');
  if (!text.startsWith(FIRST_LINE + '\n') || text.length > MAX_LENGTH) return answer('refused');
  const lock = LockService.getScriptLock();
  if (!lock.tryLock(10000)) return answer('busy');
  try {
    const store = PropertiesService.getScriptProperties();
    const today = new Date().toISOString().slice(0, 10);
    const [day, count] = (store.getProperty('sent') ?? '').split(' ');
    const sent = day === today ? Number(count) : 0;
    if (sent >= MAX_PER_DAY) return answer('full');
    const report = text.slice(FIRST_LINE.length).trim();
    const title = report.split('\n')[0].slice(0, 80);
    // Plain text, so nothing in the report can become a link or an image.
    MailApp.sendEmail(Session.getEffectiveUser().getEmail(), 'Aura: ' + title, report);
    store.setProperty('sent', today + ' ' + (sent + 1));
    return answer('sent');
  } finally {
    lock.releaseLock();
  }
}

function answer(text) {
  return ContentService.createTextOutput(text);
}
