/**
 * Browser regression checks for the production manager teacher and class forms.
 * Uses isolated catalogue fixtures and an ephemeral browser profile; no live API writes.
 */
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { spawn, execFileSync } = require('node:child_process');

const delay = (ms) => new Promise((resolve) => setTimeout(resolve, ms));
const alive = (pid) => { try { process.kill(pid, 0); return true; } catch { return false; } };

function chromePath() {
  const candidates = process.env.CHROME_PATH ? [process.env.CHROME_PATH] : [
    "C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe",
    'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe',
    'C:\\Program Files (x86)\\Google\\Chrome\\Application\\chrome.exe',
    path.join(process.env.LOCALAPPDATA || '', 'Google', 'Chrome', 'Application', 'chrome.exe'),
    '/usr/bin/google-chrome', '/usr/bin/chromium',
    '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome',
  ];
  const found = candidates.find((candidate) => fs.existsSync(candidate));
  if (!found) throw new Error('Chrome not found; set CHROME_PATH. Smoke is NOT marked PASS.');
  return found;
}

async function run() {
  let vite, chrome, ws, profile, evaluate;
  const pending = new Map();
  let failure;
  try {
    const { createServer } = await import('vite');
    vite = await createServer({
      root: path.resolve(__dirname, '../..'),
      server: { host: '127.0.0.1', port: 0, open: false },
      logLevel: 'error',
    });
    await vite.listen();
    const port = vite.httpServer.address().port;
    profile = fs.mkdtempSync(path.join(os.tmpdir(), 'edutwin_math_smoke_'));
    chrome = spawn(chromePath(), [
      '--headless=new', '--remote-debugging-port=0', `--user-data-dir=${profile}`,
      '--no-first-run', '--no-default-browser-check', '--disable-gpu', 'about:blank',
    ], { stdio: 'ignore' });
    chrome.on('error', (error) => { failure = error; });
    const portFile = path.join(profile, 'DevToolsActivePort');
    for (let i = 0; i < 100 && !fs.existsSync(portFile); i++) {
      if (failure) throw failure;
      await delay(100);
    }
    if (!fs.existsSync(portFile)) throw new Error('Chrome DevTools startup timed out.');
    const [debugPort, browserPath] = fs.readFileSync(portFile, 'utf8').trim().split(/\r?\n/);
    ws = new WebSocket(`ws://127.0.0.1:${debugPort}${browserPath}`);
    let id = 0;
    ws.onmessage = ({ data }) => {
      const message = JSON.parse(data);
      const request = pending.get(message.id);
      if (!request) return;
      pending.delete(message.id);
      clearTimeout(request.timer);
      if (message.error) request.reject(new Error(JSON.stringify(message.error)));
      else request.resolve(message.result);
    };
    ws.onclose = () => {
      for (const request of pending.values()) {
        clearTimeout(request.timer);
        request.reject(new Error('Chrome disconnected.'));
      }
      pending.clear();
    };
    await new Promise((resolve, reject) => { ws.onopen = resolve; ws.onerror = reject; });
    function send(method, params = {}, sessionId) {
      return new Promise((resolve, reject) => {
        const requestId = ++id;
        const timer = setTimeout(() => { pending.delete(requestId); reject(new Error(`CDP timeout: ${method}`)); }, 30000);
        pending.set(requestId, { resolve, reject, timer });
        ws.send(JSON.stringify({ id: requestId, method, params, ...(sessionId ? { sessionId } : {}) }));
      });
    }
    const { targetId } = await send('Target.createTarget', { url: 'about:blank' });
    const { sessionId } = await send('Target.attachToTarget', { targetId, flatten: true });
    const page = (method, params) => send(method, params, sessionId);
    evaluate = async (expression) => {
      const result = await page('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true });
      if (result.exceptionDetails) throw new Error(result.exceptionDetails.text + ': ' + result.exceptionDetails.exception?.description);
      return result.result.value;
    };
    await page('Page.enable');
    await page('Emulation.setDeviceMetricsOverride', { width: 1280, height: 920, deviceScaleFactor: 1, mobile: false });
    await page('Page.navigate', { url: 'http://127.0.0.1:'+port+'/tests/smoke/teacher-subject-fixture.html' });
    const waitFor = async expression => { for (let i=0;i<150;i++) { if (await evaluate(expression)) return; await delay(100); } throw new Error('Timed out: '+expression); };
    const click = async selector => { await evaluate('document.querySelector('+JSON.stringify(selector)+').click()'); await delay(100); };
    const set = async (selector,value) => { await evaluate('(() => { const e=document.querySelector('+JSON.stringify(selector)+'); const proto=e.tagName==="SELECT"?HTMLSelectElement.prototype:HTMLInputElement.prototype; Object.getOwnPropertyDescriptor(proto,"value").set.call(e,'+JSON.stringify(value)+'); e.dispatchEvent(new Event(e.tagName==="SELECT"?"change":"input",{bubbles:true})); })()'); await delay(100); };
    const screenshot = async name => { const result=await page('Page.captureScreenshot',{format:'png'});fs.writeFileSync(path.resolve(__dirname,'../../../../scratch/'+name+'.png'),Buffer.from(result.data,'base64')); };
    await waitFor("!!document.querySelector('#btn-create-teacher')");
    await click('#btn-create-teacher');
    await waitFor("document.querySelector('#cm-intake-form select')?.options.length === 4");
    assert.equal(await evaluate("document.querySelector('#cm-intake-form select').required"),true);
    assert.equal(await evaluate("document.querySelector('#cm-intake-form').checkValidity()"),false);
    assert.equal(await evaluate("document.querySelectorAll('#cm-intake-form input[type=password]').length"),0);
    await set('#cm-intake-form input:nth-of-type(1)','new.teacher');
    await evaluate("const inputs = document.querySelectorAll('#cm-intake-form input'); inputs[1].id='fixture-teacher-name'; inputs[2].id='fixture-teacher-dob'; inputs[3].id='fixture-teacher-email'; inputs[4].id='fixture-teacher-phone';");
    await set('#fixture-teacher-name','Nguyễn Văn An');await set('#cm-intake-form select','MATH');
    assert.equal(await evaluate("document.querySelector('[type=submit][form=cm-intake-form]').disabled"),true);
    await set('#fixture-teacher-dob','1990-05-12');
    await set('#fixture-teacher-email','bad@email');
    await set('#fixture-teacher-phone','0123456789');
    assert.equal(await evaluate("document.querySelector('[type=submit][form=cm-intake-form]').disabled"),true);
    await set('#fixture-teacher-email','new.teacher@edutwin.vn');
    await set('#fixture-teacher-phone','0912345678');
    assert.equal(await evaluate("document.querySelector('[type=submit][form=cm-intake-form]').disabled"),false);
    await screenshot('teacher-subject-create');
    await click('[type=submit][form=cm-intake-form]');
    await waitFor('window.smokeState.capturedIntakes.length === 1');
    const created=await evaluate('window.smokeState.capturedIntakes[0]');assert.equal(created.subject,'MATH');assert.equal(created.name,'Nguyễn Văn An');assert.equal(created.username,'new.teacher');
    await waitFor("document.body.textContent.includes('Synthetic-Only-2026!')");
    await evaluate("Array.from(document.querySelectorAll('button')).find(b=>b.textContent.trim()==='Đóng').click()");
    console.log('PASS teacher intake: required fields, active subject code, server validation error, generated temporary password handoff');
    await click('[id="btn-edit-teacher-teacher.english"]');
    await waitFor("!!document.querySelector('#edit-department')");
    await set('#edit-department','math');
    await click('#btn-save-edit-teacher');
    await click('[aria-label="Đóng hộp thoại"]');
    await waitFor("!document.querySelector('#edit-department') && document.body.textContent.includes('subject-change-support')");
    assert.equal(await evaluate("document.body.textContent.split('subject-change-support').length - 1"),1);
    await click('[id="btn-edit-teacher-teacher.english"]');
    await waitFor("!!document.querySelector('#edit-department')");
    assert.equal(await evaluate("document.body.textContent.includes('subject-change-support')"),false,'Opening a new edit clears the prior error');
    await set('#edit-department','math');
    await click('#btn-save-edit-teacher');
    await waitFor("document.body.textContent.includes('chuyển giao các lớp này cho giáo viên phù hợp')");
    assert.equal(await evaluate("document.querySelector('#edit-department').value"),'math');
    assert.equal(await evaluate("document.querySelector('#edit-display-name').value"),'Giáo viên Tiếng Anh');
    assert.equal(await evaluate("document.body.textContent.includes('Dữ liệu nhập vào chưa hợp lệ')"),false);
    assert.equal(await evaluate("document.body.textContent.split('subject-change-support').length - 1"),1);
    await screenshot('teacher-subject-change-blocked');
    await evaluate("Array.from(document.querySelectorAll('button')).find(b => b.textContent.trim() === 'Hủy').click()");
    console.log('PASS teacher subject change: pending-close error fallback, reopen clears stale errors, retained form values and one trace');
    await click('#switch-classes');await waitFor("!!document.querySelector('#btn-open-create-class')");await click('#btn-open-create-class');
    assert.equal(await evaluate("document.querySelector('#select-teacher').disabled"),true);
    await set('#select-subject','math');await waitFor("document.querySelector('#select-teacher')?.options.length === 3");
    let options=await evaluate("Array.from(document.querySelector('#select-teacher').options).map(o=>o.value)");assert.deepEqual(options,['','teacher.math','teacher.math2']);
    assert.equal(await evaluate("window.smokeState.teacherQueries.some(q=>q.subjectId==='math' && q.page===2)"),true,'All filtered pages must be loaded');
    await set('#select-teacher','teacher.math2');await set('#select-subject','eng');
    assert.equal(await evaluate("document.querySelector('#select-teacher').value"),'','Subject change must clear teacher selection');
    await waitFor("document.querySelector('#select-teacher')?.options.length === 2");
    options=await evaluate("Array.from(document.querySelector('#select-teacher').options).map(o=>o.value)");assert.deepEqual(options,['','teacher.english']);
    await set('#select-subject','chem');await waitFor("document.body.textContent.includes('Chưa có giáo viên đang hoạt động thuộc môn học này')");
    assert.equal(await evaluate("document.querySelector('#select-teacher').disabled"),true);
    await set('#select-subject','math');await waitFor("document.querySelector('#select-teacher')?.options.length === 3");await set('#select-teacher','teacher.math');
    await set('#input-class-name','Lớp Toán mới');await set('#input-academic-year','2026-2027');await set('#select-grade-level','10');
    await screenshot('class-subject-teachers');
    await click('#btn-submit-create-class');await waitFor('window.smokeState.capturedClasses.length === 1');
    const createdClass=await evaluate('window.smokeState.capturedClasses[0]');assert.equal(createdClass.subjectId,'math');assert.equal(createdClass.teacherId,'teacher.math');
    console.log('PASS class create: subject filtering, pagination, clearing stale teacher, empty state, matching create payload');
    await waitFor("!!document.querySelector('#btn-edit-class-math-class')");await click('#btn-edit-class-math-class');
    await waitFor("document.querySelector('#select-edit-teacher')?.options.length === 3");
    options=await evaluate("Array.from(document.querySelector('#select-edit-teacher').options).map(o=>o.value)");assert.deepEqual(options,['','teacher.math','teacher.math2']);
    console.log('PASS class edit: teacher options restricted to class subject');
  } catch (error) {
    try { console.error('Fixture failure state:', await evaluate('JSON.stringify({options:Array.from(document.querySelector("#create-department")?.options || []).map(o=>({value:o.value,text:o.text})),alerts:Array.from(document.querySelectorAll("[role=alert]")).map(e=>e.textContent),text:document.body.textContent.slice(-1400)})')); } catch { /* original failure remains authoritative */ }
    failure = error;
  } finally {
    // Shut down only resources created by this run. Cleanup failures fail the test.
    if (ws?.readyState === WebSocket.OPEN) {
      try { ws.send(JSON.stringify({ id: 999999, method: 'Browser.close' })); } catch { /* verify exit below */ }
      ws.close();
    }
    if (chrome?.pid) {
      for (let i = 0; i < 30 && alive(chrome.pid); i++) await delay(100);
      if (alive(chrome.pid)) {
        try {
          if (process.platform === 'win32') execFileSync('taskkill', ['/PID', String(chrome.pid), '/T', '/F'], { stdio: 'ignore' });
          else chrome.kill('SIGKILL');
        } catch { /* verify exit below */ }
        for (let i = 0; i < 20 && alive(chrome.pid); i++) await delay(100);
      }
      if (alive(chrome.pid)) failure ||= new Error('Smoke Chrome process leaked.');
    }
    if (profile && path.dirname(path.resolve(profile)) === path.resolve(os.tmpdir()) && path.basename(profile).startsWith('edutwin_math_smoke_')) {
      for (let i = 0; i < 10 && fs.existsSync(profile); i++) {
        try { fs.rmSync(profile, { recursive: true, force: true }); } catch { await delay(150); }
      }
      if (fs.existsSync(profile)) failure ||= new Error('Smoke profile cleanup failed.');
    }
    if (vite) await vite.close();
    if (failure) throw failure;
  }
}

run().catch((error) => { console.error(error.stack); process.exitCode = 1; });
