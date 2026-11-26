import React from 'react';
import ReactDOM from 'react-dom/client';
import { App } from './ui/App';
import './styles.css';

window.addEventListener('error', (event) => {
  window.chrome?.webview?.postMessage({
    type: 'moyu.uiHost',
    action: 'webError',
    message: event.message,
    source: event.filename,
    line: event.lineno,
    column: event.colno
  } as unknown as never);
});

window.addEventListener('unhandledrejection', (event) => {
  window.chrome?.webview?.postMessage({
    type: 'moyu.uiHost',
    action: 'webError',
    message: event.reason instanceof Error ? event.reason.message : String(event.reason ?? ''),
    source: 'unhandledrejection'
  } as unknown as never);
});

ReactDOM.createRoot(document.getElementById('root') as HTMLElement).render(
  <React.StrictMode>
    <App />
  </React.StrictMode>
);
