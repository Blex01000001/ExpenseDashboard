// 點擊位置落在第幾天（0 起算）；不在繪圖區或下方日期標籤的範圍內（例如圖例）時回傳 -1。
// 不用 ApexCharts 的 click 事件：它在觸控裝置用 touchend 觸發，點了拿不到日期，滑動捲過圖表也會觸發。
const labelAreaHeight = 32;

export function dayIndexAt(container, clientX, clientY, dayCount) {
    const plot = container.querySelector('.apexcharts-grid')?.getBoundingClientRect();
    if (!plot || clientX < plot.left || clientX >= plot.right
        || clientY < plot.top || clientY > plot.bottom + labelAreaHeight) {
        return -1;
    }
    return Math.floor((clientX - plot.left) / plot.width * dayCount);
}
