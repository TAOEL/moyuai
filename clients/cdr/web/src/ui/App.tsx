import { ApplicationMenu, Tool } from '@icon-park/react';
import '@icon-park/react/styles/index.css';

export function App() {
  return (
    <main className="moyu-retired-web-shell" aria-label="Moyu.Cdr retired Web shell">
      <section className="moyu-retired-panel">
        <div className="moyu-retired-mark">
          <ApplicationMenu />
        </div>
        <div className="moyu-retired-copy">
          <h1>Web 主面板已移除</h1>
          <p>CorelDRAW 运行时请使用 Dock、启动台和 WPF 原生参数面板。</p>
        </div>
        <div className="moyu-retired-actions" aria-label="保留功能入口说明">
          <span>
            <ApplicationMenu />
            启动台
          </span>
          <span>
            <Tool />
            原生工具面板
          </span>
        </div>
      </section>
    </main>
  );
}
