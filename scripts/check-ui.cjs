#!/usr/bin/env node
// 一個指令驗證畫面：啟動 app（用暫存資料庫，不碰 App_Data 的真實資料）→ 匯入虛構資料 → 建一條關鍵字規則
// → 檢查頁籤圖示 → 各頁面在桌面 1280 與手機 375 截圖 → 檢查水平捲動與瀏覽器錯誤 → 關閉 app。
// 有問題時結束碼為 1。需要 Playwright（雲端環境已預裝）與 python3。
//
// 用法：node scripts/check-ui.cjs [--out DIR] [--csv FILE] [--readme]
//   --out     截圖輸出資料夾（預設 artifacts/ui，已被 .gitignore 排除）
//   --csv     改用指定的 CSV（預設用 scripts/demo-data.py 產生）
//   --readme  另外更新 docs/images/dashboard.png（README 用的截圖）
const { spawn, execFileSync } = require('node:child_process');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { chromium } = require('playwright');

const root = path.resolve(__dirname, '..');
const args = process.argv.slice(2);
const option = (name, fallback) => {
  const i = args.indexOf(name);
  return i >= 0 ? args[i + 1] : fallback;
};
const outDir = path.resolve(root, option('--out', 'artifacts/ui'));
const port = 5199;
const baseUrl = `http://localhost:${port}`;

const pages = [
  { name: 'dashboard', path: '/', ready: '.month-card .apexcharts-svg' },
  { name: 'transactions', path: '/transactions', ready: '.all-transactions' },
  { name: 'import', path: '/import', ready: 'input[type=file]' },
  { name: 'keywords', path: '/keywords', ready: '.rule-row' },
  { name: 'categories', path: '/categories', ready: '.category-row' },
  { name: 'budgets', path: '/budgets', ready: '.budget-row' },
  { name: 'tags', path: '/tags', ready: '.rule-row' },
];
// 每月儀表板：路徑要用資料裡的月份（demo 資料到「今天往前 3 天」），執行時由 monthPage() 補上。
const monthPage = (year, month) => ({ name: 'month', path: `/month/${year}/${month}?currency=TWD`, ready: '.breakdown' });
const viewports = [
  { name: 'desktop', width: 1280, height: 900 },
  { name: 'phone', width: 375, height: 800 },
];

async function waitForServer(server) {
  for (let i = 0; i < 120; i++) {
    if (server.exitCode !== null) throw new Error('app 啟動失敗，見上方 dotnet 輸出');
    try {
      if ((await fetch(baseUrl)).ok) return;
    } catch { /* 還沒起來 */ }
    await new Promise(r => setTimeout(r, 1000));
  }
  throw new Error('等 app 啟動逾時（120 秒）');
}

async function main() {
  fs.mkdirSync(outDir, { recursive: true });
  const work = fs.mkdtempSync(path.join(os.tmpdir(), 'expense-check-'));
  const csv = option('--csv') ? path.resolve(option('--csv')) : path.join(work, 'demo.csv');
  if (!option('--csv')) {
    execFileSync('python3', [path.join(root, 'scripts/demo-data.py'), csv], { stdio: 'inherit' });
  }

  // detached：dotnet run 會再開子程序，結束時要整個程序群組一起關。
  const server = spawn('dotnet', ['run', '--project', 'src/ExpenseDashboard.Web', '--urls', baseUrl], {
    cwd: root,
    detached: true,
    stdio: ['ignore', 'ignore', 'inherit'],
    env: { ...process.env, ConnectionStrings__Expenses: `Data Source=${path.join(work, 'check.db')}` },
  });
  const problems = [];
  const browser = await chromium.launch();
  try {
    await waitForServer(server);
    const page = await browser.newPage({ viewport: viewports[0] });
    page.on('pageerror', e => problems.push(`頁面錯誤：${e.message}`));
    page.on('console', m => m.type() === 'error' && problems.push(`console 錯誤：${m.text()}`));

    await page.goto(`${baseUrl}/import`);
    await page.waitForTimeout(1500);   // 等 Blazor 連線
    await page.setInputFiles('input[type=file]', csv);
    console.log((await (await page.waitForSelector('.import-summary')).textContent()).trim());

    await page.goto(`${baseUrl}/keywords`);
    await page.waitForTimeout(1500);
    await page.fill('.rule-form input', '聚餐娛樂');
    await page.fill('.rule-form textarea', '聚餐\n威秀');
    await page.click('.rule-form .btn-primary');
    await page.waitForSelector('.rule-row');

    // 類別歸組：設定後重新載入仍在，清空後恢復（不影響之後的截圖）。
    const firstMapping = page.locator('.category-row input').first();
    for (const value of ['休閒', '']) {
      await page.goto(`${baseUrl}/categories`);
      await page.waitForTimeout(1500);
      await firstMapping.fill(value);
      await firstMapping.press('Tab');
      await page.locator('.save-status', { hasText: '已儲存' }).waitFor({ timeout: 5000 });
      await page.reload();
      await firstMapping.waitFor();
      const saved = await firstMapping.inputValue();
      if (saved !== value) problems.push(`類別歸組存成「${saved}」，應為「${value}」`);
    }

    // 每月預算：設定全部支出與最大的大類別，之後的儀表板截圖會顯示進度。
    await page.goto(`${baseUrl}/budgets`);
    await page.waitForTimeout(1500);
    for (const [i, value] of [[0, '40000'], [1, '12000']]) {
      const input = page.locator('.budget-row input').nth(i);
      await input.fill(value);
      await input.press('Tab');
      await page.locator('.save-status', { hasText: Number(value).toLocaleString('en-US') }).waitFor({ timeout: 5000 });
    }

    // 手機上清單很長：改最上面的項目時，錯誤訊息也要在畫面內。
    await page.setViewportSize({ width: viewports[1].width, height: 700 });
    await page.locator('.budget-row input').first().fill('-1');
    await page.locator('.budget-row input').first().press('Tab');
    try {
      await page.locator('.save-error').waitFor({ timeout: 5000 });
      const box = await page.locator('.save-error').boundingBox();
      if (box.y + box.height > 700) problems.push('手機寬度下每月預算的錯誤訊息不在畫面內');
      const shot = path.join(outDir, 'budgets-error-phone.png');
      await page.screenshot({ path: shot });
      console.log(`✓ ${path.relative(root, shot)}`);
    } catch {
      problems.push('每月預算輸入負數沒有出現錯誤訊息');
    }
    await page.setViewportSize(viewports[0]);

    // 頁籤圖示：每個 <link rel=icon|apple-touch-icon> 都要載得到。
    await page.goto(baseUrl);
    for (const href of await page.$$eval('link[rel=icon], link[rel=apple-touch-icon]', ls => ls.map(l => l.href))) {
      const status = (await fetch(href)).status;
      if (status !== 200) problems.push(`圖示 ${href} 回應 ${status}`);
    }

    // 從儀表板最新的月卡片點進去，確認「點小卡進入每月儀表板」真的可用；之後也截這一頁。
    await page.goto(baseUrl);
    await page.waitForSelector('.month-card .card-link');
    await page.waitForTimeout(1500);
    await page.click('.month-card .card-link');
    await page.waitForSelector('.breakdown', { timeout: 15000 });
    const [, year, month] = new URL(page.url()).pathname.match(/\/month\/(\d+)\/(\d+)/) ?? [];
    if (!year) problems.push(`點月卡片後沒有進入每月儀表板（目前網址 ${page.url()}）`);
    const allPages = year ? [...pages, monthPage(year, month)] : pages;

    // 月卡片的甜甜圈：滑鼠移到扇形要出現金額提示（不能被卡片連結的覆蓋層擋住），點扇形也要進入每月儀表板。
    await page.goto(baseUrl);
    await page.waitForSelector('.month-card .apexcharts-pie-area');
    await page.waitForTimeout(1500);
    // 扇形的中心點落在甜甜圈的洞上，改指向環的最上緣（第一個扇形從 12 點方向開始）。
    // 先捲到畫面內：mouse.move 用的是可視範圍座標，不會自動捲動。
    const donut = page.locator('.month-card .apexcharts-pie').first();
    await donut.scrollIntoViewIfNeeded();
    const ring = await donut.boundingBox();
    const onSlice = { x: ring.x + ring.width / 2 + 4, y: ring.y + 10 };
    await page.mouse.move(onSlice.x, onSlice.y);
    try {
      await page.waitForSelector('.month-card .apexcharts-tooltip.apexcharts-active', { timeout: 3000 });
      const tip = path.join(outDir, 'donut-tooltip-desktop.png');
      await page.locator('.month-card').first().screenshot({ path: tip });
      console.log(`✓ ${path.relative(root, tip)}`);
    } catch {
      problems.push('滑鼠移到月卡片甜甜圈的扇形沒有出現提示');
    }
    await page.mouse.click(onSlice.x, onSlice.y);
    try {
      await page.waitForSelector('.breakdown', { timeout: 15000 });
    } catch {
      problems.push(`點月卡片的甜甜圈後沒有進入每月儀表板（目前網址 ${page.url()}）`);
    }

    // 每月儀表板：點每日花費圖的某一天（長條上方的空白處也算）、日期標籤、類別，「全部支出」要跟著篩選並捲到畫面內。
    if (year) {
      await page.goto(baseUrl + monthPage(year, month).path);
      await page.waitForSelector('.daily-chart .apexcharts-bar-area');
      await page.waitForTimeout(1500);
      const dayFilter = page.locator('select[aria-label=日期篩選]');
      const listTotal = page.locator('.list-total');
      const expectFiltered = async (what, action) => {
        const clear = page.getByRole('button', { name: '清除篩選' });
        if (await clear.count()) await clear.click();
        await clear.waitFor({ state: 'detached' });
        await page.evaluate(() => window.scrollTo(0, 0));
        const before = await listTotal.textContent();
        await action();
        try {
          await clear.waitFor({ timeout: 3000 });
          await page.waitForFunction(() => {
            const top = document.getElementById('all-expenses').getBoundingClientRect().top;
            return top >= -1 && top < innerHeight;
          }, null, { timeout: 3000 });
          console.log(`✓ ${what}：${before} → ${await listTotal.textContent()}（日期 ${await dayFilter.inputValue()}）`);
        } catch {
          problems.push(`${what}後「全部支出」沒有篩選或沒有捲到畫面內`);
        }
      };
      // 第一天與最後一天都點，才抓得到位置換算的偏差；點長條上方的空白處與日期標籤都要有效。
      const days = await dayFilter.locator('option').evaluateAll(os => os.map(o => Number(o.value)).filter(v => v > 0));
      const daysInMonth = new Date(Number(year), Number(month), 0).getDate();
      const plot = page.locator('.daily-chart .apexcharts-grid').first();
      for (const [day, where] of [[days[0], '空白處'], [days.at(-1), '空白處'], [days.at(-1), '日期標籤']]) {
        await expectFiltered(`點每日花費圖 ${day} 日的${where}`, async () => {
          const box = await plot.boundingBox();
          await page.mouse.click(box.x + box.width * (day - 0.5) / daysInMonth, where === '空白處' ? box.y + 20 : box.y + box.height + 12);
        });
        if (await dayFilter.inputValue() !== String(day)) {
          problems.push(`點每日花費圖的 ${day} 日，篩到的是 ${await dayFilter.inputValue()} 日`);
        }
      }
      await page.locator('.breakdown > summary').first().click();
      await expectFiltered('點類別', () => page.locator('.breakdown[open] .link-button').first().click());
    }

    // 匯出 CSV：點連結要真的下載（不被 Blazor 當成頁面導覽），有 BOM，合計等於畫面上的年度花費。
    await page.goto(baseUrl);
    await page.waitForSelector('.export-link');
    await page.waitForTimeout(1500);
    const yearTotal = (await page.locator('.hero-value').textContent()).replace(/[^\d]/g, '');
    try {
      const [download] = await Promise.all([page.waitForEvent('download', { timeout: 10000 }), page.click('.export-link')]);
      const summary = fs.readFileSync(await download.path(), 'utf8');
      const exported = Math.round(Number(summary.trim().split(/[\r\n,]+/).at(-1)));
      if (!summary.startsWith('\uFEFF')) problems.push('匯出的 CSV 沒有 BOM，Excel 會顯示亂碼');
      if (String(exported) !== yearTotal) problems.push(`匯出的合計 ${exported} 和畫面上的 ${yearTotal} 不同`);
      console.log(`✓ 匯出 ${download.suggestedFilename()}：合計 ${exported}`);
      fs.writeFileSync(path.join(outDir, download.suggestedFilename()), summary);
    } catch (e) {
      problems.push(`點「匯出 CSV」沒有下載檔案：${e.message}`);
    }

    // 交易明細：自訂期間（日期欄位最多的狀態）＋類別＋關鍵字，筆數要變少，手機不可水平捲動。
    await page.goto(`${baseUrl}/transactions`);
    await page.waitForSelector('.all-transactions');
    await page.waitForTimeout(1500);
    const allCount = await page.locator('.list-total').textContent();
    await page.selectOption('select[aria-label=期間]', 'custom');
    await page.fill('input[aria-label=開始日期]', `${new Date().getFullYear() - 1}-06-15`);
    await page.press('input[aria-label=開始日期]', 'Tab');
    await page.fill('input[type=search]', '聚餐');
    try {
      await page.waitForFunction(before => document.querySelector('.list-total').textContent !== before
        && [...document.querySelectorAll('.all-transactions .expense-note')].every(n => n.textContent.includes('聚餐')), allCount, { timeout: 5000 });
      console.log(`✓ 交易明細篩選：${allCount} → ${await page.locator('.list-total').textContent()}`);
    } catch {
      problems.push('交易明細的期間與關鍵字篩選沒有生效');
    }
    for (const viewport of viewports) {
      await page.setViewportSize(viewport);
      const scrollWidth = await page.evaluate(() => document.documentElement.scrollWidth);
      if (scrollWidth > viewport.width) problems.push(`交易明細篩選 @${viewport.width}px 有水平捲動（寬 ${scrollWidth}px）`);
      const file = path.join(outDir, `transactions-filter-${viewport.name}.png`);
      await page.screenshot({ path: file });
      console.log(`✓ ${path.relative(root, file)}`);
    }

    for (const viewport of viewports) {
      await page.setViewportSize(viewport);
      for (const target of allPages) {
        await page.goto(baseUrl + target.path);
        await page.waitForSelector(target.ready, { timeout: 15000 });
        await page.waitForTimeout(1500);   // 等圖表動畫
        const scrollWidth = await page.evaluate(() => document.documentElement.scrollWidth);
        if (scrollWidth > viewport.width) {
          problems.push(`${target.name} @${viewport.width}px 有水平捲動（寬 ${scrollWidth}px）`);
        }
        const file = path.join(outDir, `${target.name}-${viewport.name}.png`);
        await page.screenshot({ path: file, fullPage: true });
        console.log(`✓ ${path.relative(root, file)}`);
      }
    }

    if (args.includes('--readme')) {
      await page.setViewportSize(viewports[0]);
      await page.goto(baseUrl);
      await page.waitForSelector('.month-card .apexcharts-svg');
      await page.waitForTimeout(2500);
      const bottom = await page.$eval('.month-grid .month-card', e => e.getBoundingClientRect().bottom + 16);
      const file = path.join(root, 'docs/images/dashboard.png');
      await page.screenshot({ path: file, fullPage: true, clip: { x: 0, y: 0, width: 1280, height: Math.ceil(bottom) } });
      console.log(`✓ ${path.relative(root, file)}`);
    }
    // 同步刪除預覽（只預覽，不刪除）：匯出檔少了一筆現金、完全沒有信用卡，並多一個無法辨識的欄位。
    // 會多匯入幾筆資料，所以放在其他截圖之後。
    if (!option('--csv')) {
      const [header, ...rows] = fs.readFileSync(csv, 'utf8').trimEnd().split(/\r?\n/);
      const recent = rows.slice(0, 30);
      const card = recent.slice(5, 8).map((row, i) =>
        row.replace(',現金,', ',信用卡,').replace(/[^,]+$/, `00000000-0000-4000-8000-00000000000${i}`));
      const cardFile = path.join(work, 'card.csv');
      const filteredFile = path.join(work, 'filtered.csv');
      fs.writeFileSync(cardFile, [header, ...card].join('\n') + '\n');
      fs.writeFileSync(filteredFile, [`${header},地點`, ...recent.filter((_, i) => i !== 6).map(r => `${r},台北`)].join('\n') + '\n');
      for (const file of [cardFile, filteredFile]) {
        await page.goto(`${baseUrl}/import`);
        await page.waitForTimeout(1500);
        if (file === filteredFile) await page.check('.sync-option input');
        await page.setInputFiles('input[type=file]', file);
        await page.waitForSelector(file === filteredFile ? '.delete-preview' : '.import-summary');
      }
      const checked = await page.$$eval('.missing-group input', inputs => inputs.map(i => i.checked));
      if (checked.join() !== 'true,false') problems.push(`同步刪除預覽的勾選狀態是 [${checked}]，應為現金勾選、信用卡不勾選`);
      for (const viewport of viewports) {
        await page.setViewportSize(viewport);
        const scrollWidth = await page.evaluate(() => document.documentElement.scrollWidth);
        if (scrollWidth > viewport.width) problems.push(`import-sync @${viewport.width}px 有水平捲動（寬 ${scrollWidth}px）`);
        const file = path.join(outDir, `import-sync-${viewport.name}.png`);
        await page.screenshot({ path: file, fullPage: true });
        console.log(`✓ ${path.relative(root, file)}`);
      }
    }
    // 每月花費圖加滿 5 條折線：點項目標籤要能隱藏一條線；兩種尺寸各截一張圖卡（折線選擇存在瀏覽器，所以放最後）。
    for (const viewport of viewports) {
      await page.setViewportSize(viewport);
      await page.goto(baseUrl);
      await page.waitForSelector('.chart-card .apexcharts-svg');
      await page.waitForTimeout(1500);
      const picker = page.locator('.trend-picker select');
      while (await picker.isEnabled()) {
        const count = await page.locator('.chip').count();
        await picker.selectOption(await picker.locator('option').nth(1).getAttribute('value'));
        await page.locator('.chip').nth(count).waitFor();
        await page.waitForTimeout(200);
      }
      await page.waitForTimeout(1500);
      const lines = page.locator('.chart-card .apexcharts-line-series .apexcharts-series');
      const before = await lines.count();
      const file = path.join(outDir, `trend-${viewport.name}.png`);
      await page.locator('.chart-card').screenshot({ path: file });
      console.log(`✓ ${path.relative(root, file)}`);
      await page.locator('.chip-toggle').first().click();
      await page.waitForTimeout(1500);
      const after = await lines.count();
      if (before !== 5 || after !== 4) problems.push(`每月花費圖 @${viewport.width}px：隱藏一條線前後是 ${before}、${after} 條，應為 5、4`);
    }
  } finally {
    await browser.close();
    try { process.kill(-server.pid, 'SIGTERM'); } catch { /* 已結束 */ }
    fs.rmSync(work, { recursive: true, force: true });
  }

  if (problems.length > 0) {
    console.error(`\n✗ ${problems.length} 個問題：\n- ${problems.join('\n- ')}`);
    process.exit(1);
  }
  console.log('\n✓ 沒有發現問題');
}

main().catch(e => {
  console.error(`✗ ${e.message}`);
  process.exit(1);
});
