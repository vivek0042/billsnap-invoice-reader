import { useCallback, useEffect, useState } from 'react';
import Overview from './Overview.jsx';
import Review from './Review.jsx';

export async function call(path, options) {
  const response = await fetch(`/api${path}`, options);
  const data = await response.json().catch(() => null);
  if (!response.ok) throw new Error(data?.message ?? `Request failed (${response.status})`);
  return data;
}

export default function App() {
  const [invoices, setInvoices] = useState([]);
  const [ai, setAi] = useState(false);
  const [openId, setOpenId] = useState(null);
  const [busy, setBusy] = useState('');
  const [error, setError] = useState('');
  const [dragging, setDragging] = useState(false);

  const load = useCallback(async () => setInvoices(await call('/invoices')), []);

  useEffect(() => {
    Promise.all([call('/status').then((s) => setAi(s.ai)), load()]).catch((e) => setError(e.message));
  }, [load]);

  async function run(label, action) {
    setBusy(label);
    setError('');
    try {
      await action();
      await load();
    } catch (e) {
      setError(e.message);
    } finally {
      setBusy('');
    }
  }

  const upload = (files) =>
    run('Reading your bill…', async () => {
      let last;
      for (const file of files) {
        const body = new FormData();
        body.append('file', file);
        last = await call('/invoices', { method: 'POST', body });
      }
      if (last) setOpenId(last.id);
    });

  const open = invoices.find((i) => i.id === openId);

  return (
    <>
      <nav>
        <button className="brand" onClick={() => setOpenId(null)}>Bill<b>Snap</b></button>
        <span className={`badge ${ai ? 'ok' : 'warn'}`}>{ai ? 'AI reading on' : 'Demo mode: AI key not set'}</span>
        <a className="button ghost" href="/api/export.csv">Export to Excel (CSV)</a>
      </nav>
      <main>
        {error && <p className="alert" role="alert">{error}</p>}
        {open ? (
          <Review key={open.id} invoice={open} run={run} close={() => setOpenId(null)} />
        ) : (
          <>
            <label
              className={`drop ${dragging ? 'over' : ''}`}
              onDragOver={(e) => { e.preventDefault(); setDragging(true); }}
              onDragLeave={() => setDragging(false)}
              onDrop={(e) => { e.preventDefault(); setDragging(false); upload(e.dataTransfer.files); }}
            >
              <strong>{busy || 'Drop a bill here, or click to choose'}</strong>
              <span>JPG, PNG or PDF, up to 4 MB{ai ? '' : '. Without an AI key you type the fields yourself.'}</span>
              <input type="file" accept="image/jpeg,image/png,application/pdf" multiple disabled={!!busy}
                onChange={(e) => { upload(e.target.files); e.target.value = ''; }} />
            </label>
            <p className="center note">
              This is a demo: do not upload confidential documents. Only you can see your bills, and they are removed after a day.
            </p>
            {invoices.length === 0 ? (
              <p className="center">
                <button disabled={!!busy} onClick={() => run('Loading samples…', () => call('/samples', { method: 'POST' }))}>
                  Try it with 3 sample bills
                </button>
              </p>
            ) : (
              <Overview invoices={invoices} open={setOpenId} />
            )}
          </>
        )}
      </main>
    </>
  );
}
