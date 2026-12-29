import test from 'node:test';
import assert from 'node:assert/strict';
import { parseDocumentRows } from '../src/actions/documentRows.ts';

const FROM = '2024-01-01';
const TO = '2024-12-31';

function parentRow(overrides = {}) {
  const p = {
    idx: '1',
    voucher: '123456',
    ps: '2024-03-01',
    pe: '2024-05-31',
    td: '2024-06-10',
    amt: '1,234.56',
    ...overrides,
  };
  return [p.idx, p.voucher, p.ps, p.pe, p.td, p.amt];
}

function detailRow(overrides = {}) {
  const d = {
    idx: '1',
    project: '增值税',
    item: '增值税税目',
    ps: '2024-03-01',
    pe: '2024-04-30',
    amt: '500.00',
    ...overrides,
  };
  return [d.idx, d.project, d.item, d.ps, d.pe, d.amt];
}

function row(parent, details) {
  return { parent, details };
}

test('空数据返回空数组', () => {
  assert.deepEqual(parseDocumentRows([], FROM, TO), []);
});

test('正常合成数据解析并展开明细', () => {
  const raw = [
    row(parentRow(), [
      detailRow(),
      detailRow({ idx: '2', ps: '2024-04-01', pe: '2024-05-31', amt: '734.56' }),
    ]),
  ];
  const out = parseDocumentRows(raw, FROM, TO);
  assert.equal(out.length, 2);
  assert.deepEqual(out[0], {
    voucherNo: '123456',
    treasuryDate: '2024-06-10',
    project: '增值税',
    item: '增值税税目',
    periodStart: '2024-03-01',
    periodEnd: '2024-04-30',
    amount: 500,
  });
  assert.equal(out[1].periodEnd, '2024-05-31');
  assert.equal(out[1].amount, 734.56);
});

test('允许千分位、整数金额与负数并精确核对到分', () => {
  const raw = [
    row(parentRow({ amt: '-1,000' }), [
      detailRow({ amt: '-600.50' }),
      detailRow({ idx: '2', pe: '2024-05-31', amt: '-399.50' }),
    ]),
  ];
  const out = parseDocumentRows(raw, FROM, TO);
  assert.equal(out.length, 2);
  assert.equal(out[0].amount, -600.5);
  assert.equal(out[1].amount, -399.5);
});

test('重复明细保留', () => {
  const dup = (idx) => detailRow({ idx, pe: '2024-05-31', amt: '617.28' });
  const raw = [row(parentRow({ amt: '1,734.56' }), [detailRow(), dup('2'), dup('3')])];
  const out = parseDocumentRows(raw, FROM, TO);
  assert.equal(out.length, 3);
  assert.deepEqual(out[1], out[2]);
});

test('缺少明细抛错', () => {
  assert.throws(() => parseDocumentRows([row(parentRow(), [])], FROM, TO), /明细/);
});

test('凭证号长度不合法抛错且报错不含敏感值', () => {
  const raw = [row(parentRow({ voucher: '12345' }), [detailRow({ pe: '2024-05-31', amt: '1,234.56' })])];
  assert.throws(
    (err) => {
      try {
        parseDocumentRows(raw, FROM, TO);
      } catch (e) {
        assert.match(e.message, /[\u4e00-\u9fff]/);
        assert.doesNotMatch(e.message, /12345/);
        throw e;
      }
    },
    /凭证号/,
  );
});

test('虚假日期抛错', () => {
  const raw = [row(parentRow({ ps: '2024-02-30' }), [detailRow()])];
  assert.throws(() => parseDocumentRows(raw, FROM, TO), /日期/);
});

test('所属期超出from/to区间抛错', () => {
  const raw = [row(parentRow({ ps: '2023-12-31' }), [detailRow({ ps: '2023-12-31' })])];
  assert.throws(() => parseDocumentRows(raw, FROM, TO), /区间/);
});

test('父级起止不等于明细最早最晚抛错', () => {
  const raw = [
    row(parentRow({ ps: '2024-03-05' }), [
      detailRow({ ps: '2024-03-01' }),
      detailRow({ idx: '2', pe: '2024-05-31', amt: '734.56' }),
    ]),
  ];
  assert.throws(() => parseDocumentRows(raw, FROM, TO), /所属期/);
});

test('父级所属期外扩于明细抛错', () => {
  const details = () => [detailRow(), detailRow({ idx: '2', pe: '2024-05-31', amt: '734.56' })];
  assert.throws(
    () => parseDocumentRows([row(parentRow({ ps: '2024-02-01' }), details())], FROM, TO),
    /所属期/,
  );
  assert.throws(
    () => parseDocumentRows([row(parentRow({ pe: '2024-06-30' }), details())], FROM, TO),
    /所属期/,
  );
});

test('序号不从1连续抛错', () => {
  const raw = [row(parentRow(), [detailRow(), detailRow({ idx: '3', pe: '2024-05-31', amt: '734.56' })])];
  assert.throws(() => parseDocumentRows(raw, FROM, TO), /序号/);
});

test('父子金额按分核对不一致抛错', () => {
  const raw = [
    row(parentRow({ amt: '1,234.57' }), [
      detailRow(),
      detailRow({ idx: '2', pe: '2024-05-31', amt: '734.56' }),
    ]),
  ];
  assert.throws(() => parseDocumentRows(raw, FROM, TO), /金额/);
});

test('非标准金额格式抛错', () => {
  const badAmounts = ['1,23', '0123', '+100', '1e3', '100.001', '1,2345', '-0', '', 'abc'];
  for (const amt of badAmounts) {
    const raw = [row(parentRow({ amt }), [detailRow({ pe: '2024-05-31', amt })])];
    assert.throws(() => parseDocumentRows(raw, FROM, TO), {
      message: /金额/,
    }, `金额 ${JSON.stringify(amt)} 应被拒绝`);
  }
});

test('超出安全整数范围的金额抛错', () => {
  const raw = [
    row(parentRow({ amt: '99,999,999,999,999,999.99' }), [
      detailRow({ pe: '2024-05-31', amt: '9999999999999999999' }),
    ]),
  ];
  assert.throws(() => parseDocumentRows(raw, FROM, TO), /安全整数/);
});

test('字段数量不合法抛错', () => {
  assert.throws(() => parseDocumentRows([{ parent: ['1'], details: [] }], FROM, TO), /字段数量/);
  assert.throws(
    () => parseDocumentRows([{ parent: parentRow(), details: [['1', 'x']] }], FROM, TO),
    /字段数量/,
  );
});

test('from/to本身非法抛错', () => {
  assert.throws(() => parseDocumentRows([], '2024-13-01', TO), /日期/);
  assert.throws(() => parseDocumentRows([], TO, FROM), /区间/);
});

test('多父级时父级序号分别从1连续', () => {
  const raw = [
    row(parentRow({ voucher: '123456' }), [detailRow(), detailRow({ idx: '2', pe: '2024-05-31', amt: '734.56' })]),
    row(parentRow({ idx: '2', voucher: '654321' }), [detailRow(), detailRow({ idx: '2', pe: '2024-05-31', amt: '734.56' })]),
  ];
  const out = parseDocumentRows(raw, FROM, TO);
  assert.equal(out.length, 4);
  assert.deepEqual(out.map((d) => d.voucherNo), ['123456', '123456', '654321', '654321']);
});
