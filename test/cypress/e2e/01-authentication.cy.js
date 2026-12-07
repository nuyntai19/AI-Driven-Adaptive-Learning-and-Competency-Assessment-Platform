const { expectProblem, unique } = require('../support/validation');

describe('Authentication validation and browser input safety', () => {
  it('loads the forced-password dialog, validates confirmation and signs in after rotation', () => {
    const username = unique('CYP_FIRST_LOGIN');
    const newPassword = 'Disposable-Changed-2026!';
    cy.apiLogin('manager').then(token => cy.api(token, 'POST', '/center-accounts/students', {
      preview: false, rows: [{ username, name: 'Học sinh QA đổi mật khẩu', grade: 10, classIds: [], contact: {} }],
    }).then(created => {
      expect(created.status).to.eq(200);
      const temporaryPassword = created.body.issued[0].temporaryPassword;
      cy.visit('/dang-nhap');
      cy.get('#centerCode').type('EDUTWIN_A', { log: false });
      cy.get('#username').type(username, { log: false });
      cy.get('#password').type(temporaryPassword, { log: false });
      cy.get('form button[type=submit]').click();
      cy.get('[role=dialog]').should('contain.text', 'Đổi mật khẩu tạm trước khi tiếp tục');
      cy.get('[role=dialog] input').eq(0).type(temporaryPassword, { log: false });
      cy.get('[aria-label="Hiện mật khẩu hiện tại"]').click();
      cy.get('[role=dialog] input').eq(0).should('have.attr', 'type', 'text');
      cy.get('[aria-label="Ẩn mật khẩu hiện tại"]').click();
      cy.get('[role=dialog] input').eq(0).should('have.attr', 'type', 'password');
      cy.get('[role=dialog] input').eq(1).type(newPassword, { log: false });
      cy.get('[role=dialog] input').eq(2).type('Mismatched-Password-2026!', { log: false });
      cy.get('[role=dialog] form button[type=submit]').click();
      cy.get('[role=dialog]').should('contain.text', 'Xác nhận mật khẩu mới không khớp');
      cy.get('[role=dialog] input').eq(2).clear().type(newPassword, { log: false });
      cy.get('[role=dialog] form button[type=submit]').click();
      cy.location('pathname').should('eq', '/dang-nhap');
      cy.get('#centerCode').clear().type('EDUTWIN_A', { log: false });
      cy.get('#username').clear().type(username, { log: false });
      cy.get('#password').clear().type(newPassword, { log: false });
      cy.get('form button[type=submit]').click();
      cy.location('pathname').should('not.eq', '/dang-nhap');
      cy.get('[role=dialog]').should('not.exist');
    }));
  });
  const valid = { centerCode: 'EDUTWIN_A', username: 'student01', password: 'Disposable-wrong-password!' };
  for (const [name, patch] of [
    ['missing center', { centerCode: '' }], ['whitespace center', { centerCode: '   ' }],
    ['oversized center', { centerCode: 'A'.repeat(33) }], ['missing username', { username: '' }],
    ['whitespace username', { username: '   ' }], ['oversized username', { username: 'a'.repeat(101) }],
    ['missing password', { password: '' }],
  ]) {
    it(`rejects ${name} through the real API`, () => cy.expectRejected(null, 'POST', '/auth/login', { ...valid, ...patch }));
  }
  for (const value of ["' OR 1=1 --", '<script>window.__edutwinXss=1</script>', '../student01']) {
    it(`does not authenticate injected identity ${value.slice(0, 24)}`, () => {
      cy.api(null, 'POST', '/auth/login', { ...valid, username: value }).then(r => {
        expectProblem(r, 401, null);
        expect(r.body).not.to.have.property('accessToken');
      });
    });
  }
  it('trims center and username while preserving a valid password', () => {
    cy.task('isolated:credentials', 'student', { log: false }).then(a => {
      cy.api(null, 'POST', '/auth/login', { ...a, centerCode: ` ${a.centerCode} `, username: ` ${a.username} ` })
        .its('status').should('eq', 200);
    });
  });
  it('the browser blocks empty required fields before issuing a login request', () => {
    let requests = 0;
    cy.intercept('POST', '**/api/v1/auth/login', () => { requests++; });
    cy.visit('/dang-nhap');
    cy.get('form button[type="submit"]').click();
    cy.get('#centerCode').then($input => expect($input[0].validity.valid).to.eq(false));
    cy.then(() => expect(requests).to.eq(0));
    cy.location('pathname').should('eq', '/dang-nhap');
  });
  it('a real browser login reaches the student workspace', () => {
    cy.uiLogin('student');
    cy.get('a[href^="/hoc-tap/tong-quan"]').should('exist');
    cy.location('pathname').should('not.eq', '/dang-nhap');
  });
});
