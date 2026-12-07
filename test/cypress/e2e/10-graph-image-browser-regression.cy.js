const { IDS, question, assignment, unique } = require('../support/validation');

// Real Chrome pages and API responses on the ownership-verified disposable stack.
// API setup creates fixtures; the actions under test are performed through the UI.
const graphUrl = id => `/giao-vien/do-thi-tri-thuc?subjectId=${IDS.math}&gradeLevel=10&graphVersionId=${id}`;
function uiLogin(role) {
  cy.clearAllCookies(); cy.clearAllLocalStorage(); cy.uiLogin(role);
}
function graphFixture(action) {
  return cy.apiLogin('teacher').then(token =>
    cy.api(token, 'GET', `/knowledge/graph/versions?subjectId=${IDS.math}&gradeLevel=10`).then(r => {
      expect(r.status).to.eq(200);
      const version = r.body.data.find(v => v.status === 'Published' && v.edgeMappings.some(e => e.relationType === 'PrerequisiteOf'));
      expect(version, 'a real published graph with prerequisite edges').to.exist;
      return cy.api(token, 'GET', `/knowledge/graph?subjectId=${IDS.math}`).then(g => {
        expect(g.status).to.eq(200);
        const edge = g.body.data.edges.find(e => e.relationType === 'PrerequisiteOf' && version.edgeMappings.some(m => m.edgeId === e.edgeId));
        expect(edge).to.exist;
        const name = id => g.body.data.nodes.find(n => n.nodeId === id).nodeName;
        return action({ token, version, edge, name });
      });
    }));
}
function copyThroughUi(version) {
  cy.intercept('POST', '**/api/v1/knowledge/graph/versions').as('copyGraph');
  cy.visit(graphUrl(version.graphVersionId));
  cy.contains('button', /^Sao chép thành bản nháp$/).should('be.visible').click();
  return cy.wait('@copyGraph').then(r => {
    expect(r.response.statusCode).to.eq(200);
    const draft = r.response.body.data;
    cy.location('search').should('contain', draft.graphVersionId);
    cy.contains('button', /^Lưu bản nháp$/).should('be.visible');
    return cy.wrap(draft);
  });
}
function openStructure() {
  cy.contains('summary', 'Chủ đề và quan hệ trong khung').then($summary => {
    if (!$summary.parent().prop('open')) cy.wrap($summary).click();
  });
}
function editFirstWeight(value) {
  openStructure();
  cy.contains('button', /^Chi tiết quan hệ$/).first().click();
  cy.get('#kg-edge-weight').should('be.visible').clear().type(value);
}

describe('Graph and question-image regression through real browser forms', () => {
  beforeEach(() => cy.viewport(1920, 1080));

  it('copies a published graph through the UI and rejects a prerequisite cycle without saving it', () => graphFixture(({ token, version, edge, name }) => {
    uiLogin('teacher');
    copyThroughUi(version).then(draft => {
      const before = draft.edgeMappings;
      cy.contains('button', /^Tạo liên kết$/).should('be.enabled').click();
      cy.contains('.kg-list-row', name(edge.targetNodeId)).contains('button', 'Chọn chủ đề này').click();
      cy.contains('.kg-list-row', name(edge.sourceNodeId)).contains('button', 'Chọn chủ đề này').click();
      // A retry can reuse the catalog relation created by the earlier rejected save.
      cy.get('[role="dialog"]').contains('button[type="submit"]', /^(Tạo liên kết|Thêm quan hệ có sẵn vào khung)$/).click();
      cy.get('[role="dialog"]').should('not.exist');
      cy.intercept('PUT', `**/api/v1/knowledge/graph/versions/${draft.graphVersionId}`).as('saveCycle');
      cy.contains('button', /^Lưu bản nháp$/).should('be.enabled').click();
      cy.wait('@saveCycle').then(r => {
        expect(r.response.statusCode).to.eq(400);
        expect(r.response.body.errorCode).to.eq('VALIDATION_FAILED');
      });
      cy.contains(/chu trình|vòng lặp/i).should('be.visible');
      cy.api(token, 'GET', `/knowledge/graph/versions?subjectId=${IDS.math}&gradeLevel=10`).then(r => {
        expect(r.body.data.find(v => v.graphVersionId === draft.graphVersionId).edgeMappings).to.deep.eq(before);
      });
      cy.contains('[role="alert"]', 'Quan hệ tiên quyết có chu trình.').scrollIntoView().screenshot('browser-graph-cycle-blocked', { overwrite: true });
    });
  }));

  it('shows a real concurrent-save conflict, preserves the winner, then publishes a fork without changing the old topology', () => graphFixture(({ token, version }) => {
    const oldMappings = version.edgeMappings;
    uiLogin('teacher');
    copyThroughUi(version).then(draft => {
      editFirstWeight('0.25');
      const winner = draft.edgeMappings.map((e, i) => i === 0 ? { ...e, weight: 0.35 } : e);
      cy.api(token, 'PUT', `/knowledge/graph/versions/${draft.graphVersionId}`, {
        rowVersion: draft.rowVersion, nodeMappings: draft.nodeMappings, edgeMappings: winner,
      }).its('status').should('eq', 200);
      cy.intercept('PUT', `**/api/v1/knowledge/graph/versions/${draft.graphVersionId}`).as('staleSave');
      cy.contains('button', /^Lưu bản nháp$/).click();
      cy.wait('@staleSave').then(r => {
        expect(r.response.statusCode).to.eq(409);
        expect(r.response.body.errorCode).to.eq('CONCURRENCY_CONFLICT');
      });
      cy.contains('Khung vừa thay đổi ở phiên khác.').should('be.visible');
      cy.get('#kg-edge-weight').should('have.value', '0.25');
      cy.contains('[role="alert"]', 'Khung vừa thay đổi ở phiên khác.').scrollIntoView().screenshot('browser-graph-concurrent-save', { overwrite: true });
      cy.reload();
      openStructure();
      cy.contains('button', /^Chi tiết quan hệ$/).first().click();
      cy.get('#kg-edge-weight').should('have.value', '0.35').clear().type('0.45');
      cy.contains('button', /^Lưu bản nháp$/).click();
      cy.wait('@staleSave').its('response.statusCode').should('eq', 200);
      cy.contains('button', /^Rà soát & duyệt$/).should('be.enabled').click();
      cy.get('[role="dialog"]').find('input[type="checkbox"]').check();
      cy.intercept('POST', `**/api/v1/knowledge/graph/versions/${draft.graphVersionId}/publish`).as('publishFork');
      cy.get('[role="dialog"]').contains('button', 'Duyệt và dùng làm khung hiện hành').click();
      cy.wait('@publishFork').its('response.statusCode').should('eq', 200);
      cy.api(token, 'GET', `/knowledge/graph/versions?subjectId=${IDS.math}&gradeLevel=10`).then(r => {
        expect(r.body.data.find(v => v.graphVersionId === version.graphVersionId).edgeMappings).to.deep.eq(oldMappings);
        const fork = r.body.data.find(v => v.graphVersionId === draft.graphVersionId);
        expect(fork.status).to.eq('Published'); expect(fork.isCurrent).to.eq(true);
        expect(fork.edgeMappings[0].weight).to.eq(0.45);
      });
      cy.visit(graphUrl(version.graphVersionId));
      cy.contains('Bạn đang xem phiên bản này.').should('be.visible');
      cy.contains('button', /^Lưu bản nháp$/).should('not.exist');
      cy.screenshot('browser-published-graph-history', { capture: 'fullPage', overwrite: true });
    });
  }));

  it('uploads an image-only question in the teacher editor, persists after reload and displays it to the assigned student only', () => {
    cy.apiLogin('teacher').then(token => cy.api(token, 'POST', '/questions', question()).then(created => {
      expect(created.status).to.eq(201);
      const id = created.body.data.questionId;
      uiLogin('teacher');
      cy.visit(`/giao-vien/cau-hoi/${id}`);
      cy.get('[role="textbox"][contenteditable="true"]').first().should('be.visible');
      cy.get('input[aria-label="Chọn ảnh đề bài"]').selectFile({
        contents: Cypress.Buffer.from('not a PNG'), fileName: 'corrupt.png', mimeType: 'image/png',
      }, { force: true });
      cy.get('[role="alert"]').should('be.visible');
      cy.window().then(win => {
        const canvas = win.document.createElement('canvas'); canvas.width = 480; canvas.height = 180;
        const ctx = canvas.getContext('2d'); ctx.fillStyle = '#ffffff'; ctx.fillRect(0, 0, 480, 180);
        ctx.fillStyle = '#123456'; ctx.font = '30px sans-serif'; ctx.fillText('Tính: 1 + 1 = ?', 35, 80);
        ctx.font = '18px sans-serif'; ctx.fillText('Ảnh đề bài kiểm thử', 35, 135);
        return canvas.toDataURL('image/png').split(',')[1];
      }).then(png => cy.get('input[aria-label="Chọn ảnh đề bài"]').selectFile({
        contents: Cypress.Buffer.from(png, 'base64'), fileName: 'de-bai.png', mimeType: 'image/png',
      }, { force: true }));
      cy.get('img[alt="Xem trước ảnh đề bài"]').should('be.visible');
      cy.get('[role="textbox"][contenteditable="true"]').first().clear();
      cy.intercept('PATCH', `**/api/v1/questions/${id}`).as('saveImage');
      cy.contains('button', /^Cập nhật câu hỏi$/).click();
      cy.wait('@saveImage').then(r => {
        expect(r.request.body.imageDataUrl).to.match(/^data:image\/png;base64,/);
        expect(r.request.body.questionText).to.eq('');
        expect(r.response.statusCode).to.eq(200); expect(r.response.body.data.hasImage).to.eq(true);
      });
      cy.visit(`/giao-vien/cau-hoi/${id}`);
      cy.get('img[alt="Ảnh đề bài"]').should('be.visible').and($img => expect($img[0].naturalWidth).to.be.greaterThan(0));
      cy.reload();
      cy.get('img[alt="Ảnh đề bài"]').should('be.visible');
      cy.api(token, 'GET', `/questions/${id}`).then(read => cy.api(token, 'POST', `/questions/${id}/activate`, { rowVersion: read.body.data.rowVersion })).its('status').should('eq', 200);
      cy.api(token, 'POST', '/assignments', { ...assignment(), title: unique('CYP_IMAGE_UI'), questionIds: [id], targetMode: 'SelectedStudents', studentIds: [IDS.student] }).then(a => {
        expect(a.status).to.eq(201);
        const assigned = a.body.data;
        cy.api(token, 'POST', `/assignments/${assigned.assignmentId}/publish`, { rowVersion: assigned.rowVersion }).its('status').should('eq', 200);
        uiLogin('student');
        cy.visit(`/hoc-tap/bai-tap/${assigned.assignmentId}?subjectId=${IDS.math}&classId=${IDS.mathClass}`);
        cy.contains('a', /Bắt đầu làm bài|Tiếp tục làm bài/).click();
        // A timed assignment has a separate confirmation screen before revealing its questions.
        cy.contains('button', /^Bắt đầu làm bài/).should('be.visible').click();
        cy.get('img[alt="Ảnh đề bài"]').should('be.visible').and($img => expect($img[0].naturalWidth).to.be.greaterThan(0));
        cy.screenshot('browser-student-image-question', { capture: 'fullPage', overwrite: true });
        cy.apiLogin('student2').then(other => cy.api(other, 'GET', `/questions/${id}/image`).its('status').should('eq', 404));
        cy.apiLogin('foreignStudent').then(other => cy.api(other, 'GET', `/questions/${id}/image`).its('status').should('eq', 404));
      });
    }));
  });
});
