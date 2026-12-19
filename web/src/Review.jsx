import { useState } from 'react';
import { call } from './App.jsx';

const FIELDS = [
  ['vendor', 'Vendor', 'text'],
  ['gstin', 'GSTIN', 'text'],
  ['number', 'Invoice number', 'text'],
  ['date', 'Date', 'date'],
  ['tax', 'GST amount', 'number'],
  ['total', 'Total', 'number'],
];

export default function Review({ invoice, run, close }) {
  const [data, setData] = useState(invoice.data);
  const set = (key, value, type) => setData({ ...data, [key]: value === '' ? null : type === 'number' ? Number(value) : value });
  const setItem = (index, key, value) =>
    setData({ ...data, items: data.items.map((item, i) => (i === index ? { ...item, [key]: value } : item)) });
  const file = `/api/invoices/${invoice.id}/file`;

  const save = (approved) =>
    run('Saving…', async () => {
      const items = data.items.map((i) => ({ ...i, quantity: Number(i.quantity) || 0, amount: Number(i.amount) || 0 }));
      await call(`/invoices/${invoice.id}`, {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ data: { ...data, items }, approved }),
      });
      if (approved) close();
    });

  const remove = () =>
    window.confirm('Delete this bill?') &&
    run('Deleting…', async () => {
      await call(`/invoices/${invoice.id}`, { method: 'DELETE' });
      close();
    });

  return (
    <div className="review">
      <section className="card document">
        {invoice.contentType === 'application/pdf'
          ? <iframe title="Bill" src={file} />
          : <img alt={`Scan of ${invoice.fileName}`} src={file} />}
      </section>
      <section className="card">
        <button className="link" onClick={close}>← All bills</button>
        {invoice.warnings.map((w) => <p className="alert" key={w}>{w}</p>)}
        <div className="fields">
          {FIELDS.map(([key, label, type]) => (
            <label key={key} className={invoice.lowConfidence.includes(key) ? 'unsure' : ''}>
              {label}{invoice.lowConfidence.includes(key) && ' (please check)'}
              <input type={type} step="any" value={data[key] ?? ''} onChange={(e) => set(key, e.target.value, type)} />
            </label>
          ))}
        </div>
        <h2>Items</h2>
        {data.items.map((item, i) => (
          <div className="item" key={i}>
            <input aria-label="Description" value={item.description} onChange={(e) => setItem(i, 'description', e.target.value)} />
            <input aria-label="Quantity" type="number" step="any" value={item.quantity} onChange={(e) => setItem(i, 'quantity', e.target.value)} />
            <input aria-label="Amount" type="number" step="any" value={item.amount} onChange={(e) => setItem(i, 'amount', e.target.value)} />
            <button className="ghost" aria-label="Remove item" onClick={() => setData({ ...data, items: data.items.filter((_, x) => x !== i) })}>×</button>
          </div>
        ))}
        <button className="link" onClick={() => setData({ ...data, items: [...data.items, { description: '', quantity: 1, amount: 0 }] })}>+ Add item</button>
        <div className="actions">
          <button onClick={() => save(true)}>Approve</button>
          <button className="ghost" onClick={() => save(false)}>Save</button>
          <button className="ghost danger" onClick={remove}>Delete</button>
        </div>
      </section>
    </div>
  );
}
