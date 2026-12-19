export const rupees = (n) =>
  new Intl.NumberFormat('en-IN', { style: 'currency', currency: 'INR', maximumFractionDigits: 0 }).format(n ?? 0);

function sumBy(invoices, key) {
  const totals = new Map();
  for (const { data } of invoices) {
    const k = key(data);
    if (k) totals.set(k, (totals.get(k) ?? 0) + (data.total ?? 0));
  }
  return [...totals];
}

function Bars({ title, rows }) {
  const max = Math.max(...rows.map(([, v]) => v), 1);
  return (
    <section className="card">
      <h2>{title}</h2>
      {rows.map(([label, value]) => (
        <div className="bar" key={label}>
          <span>{label}</span>
          <i><em style={{ width: `${(value / max) * 100}%` }} /></i>
          <b>{rupees(value)}</b>
        </div>
      ))}
    </section>
  );
}

export default function Overview({ invoices, open }) {
  const total = invoices.reduce((sum, i) => sum + (i.data.total ?? 0), 0);
  const tax = invoices.reduce((sum, i) => sum + (i.data.tax ?? 0), 0);
  const attention = invoices.filter((i) => i.warnings.length).length;
  const month = (d) => d.date?.slice(0, 7);
  const monthName = (m) => new Date(`${m}-01`).toLocaleDateString('en-IN', { month: 'short', year: 'numeric' });

  return (
    <>
      <div className="stats">
        <div className="card"><small>Total spend</small><strong>{rupees(total)}</strong></div>
        <div className="card"><small>GST paid</small><strong>{rupees(tax)}</strong></div>
        <div className="card"><small>Bills</small><strong>{invoices.length}</strong></div>
        <div className={`card ${attention ? 'flag' : ''}`}><small>Need attention</small><strong>{attention}</strong></div>
      </div>
      <div className="two">
        <Bars title="Spend by vendor" rows={sumBy(invoices, (d) => d.vendor).sort((a, b) => b[1] - a[1]).slice(0, 5)} />
        <Bars title="Spend by month" rows={sumBy(invoices, month).sort().map(([m, v]) => [monthName(m), v])} />
      </div>
      <section className="card scroll">
        <table>
          <thead><tr><th>Vendor</th><th>Number</th><th>Date</th><th className="num">Total</th><th>Status</th></tr></thead>
          <tbody>
            {invoices.map((i) => (
              <tr key={i.id}>
                <td><button className="link" onClick={() => open(i.id)}>{i.data.vendor || i.fileName}</button></td>
                <td>{i.data.number}</td>
                <td>{i.data.date}</td>
                <td className="num">{i.data.total == null ? '' : rupees(i.data.total)}</td>
                <td>
                  <span className={`badge ${i.approved ? 'ok' : i.warnings.length ? 'warn' : ''}`}>
                    {i.approved ? 'Approved' : i.warnings.length ? 'Check' : 'Ready'}
                  </span>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </section>
    </>
  );
}
