import ReactEChartsCore from 'echarts-for-react/lib/core';
import { LineChart, type LineSeriesOption } from 'echarts/charts';
import {
  GridComponent,
  TooltipComponent,
  type GridComponentOption,
  type TooltipComponentOption,
} from 'echarts/components';
import * as echarts from 'echarts/core';
import { SVGRenderer } from 'echarts/renderers';
import dayjs from 'dayjs';
import type { BootRecordInfo } from '../../api/contracts.gen';

// 按需引入（ADR-0008 §1），只打包折线图需要的部分
echarts.use([LineChart, GridComponent, TooltipComponent, SVGRenderer]);

type TrendOption = echarts.ComposeOption<
  LineSeriesOption | GridComponentOption | TooltipComponentOption
>;

export interface BootTrendChartProps {
  /** 按开机时间倒序 */
  boots: readonly BootRecordInfo[];
  selectedIndex: number;
  onSelect: (index: number) => void;
}

/** 最近几次开机的总耗时（秒）折线图，从左到右按时间先后；点击点选中对应那次开机。 */
export function BootTrendChart({ boots, selectedIndex, onSelect }: BootTrendChartProps) {
  const chronological = [...boots].reverse();
  const selectedPoint = boots.length - 1 - selectedIndex;

  const option: TrendOption = {
    grid: { left: 48, right: 24, top: 24, bottom: 32 },
    tooltip: { trigger: 'axis', valueFormatter: (value) => `${String(value)} 秒` },
    xAxis: {
      type: 'category',
      data: chronological.map((boot) => dayjs(boot.bootStartedAt).format('MM-DD HH:mm')),
    },
    yAxis: { type: 'value', name: '秒' },
    series: [
      {
        type: 'line',
        name: '开机耗时',
        symbolSize: 8,
        data: chronological.map((boot, index) => ({
          value: Math.round(boot.bootTimeMs / 100) / 10,
          symbolSize: index === selectedPoint ? 14 : 8,
        })),
      },
    ],
  };

  const onEvents = {
    click: (params: { dataIndex?: number }) => {
      if (typeof params.dataIndex === 'number') {
        onSelect(boots.length - 1 - params.dataIndex);
      }
    },
  };

  return (
    <ReactEChartsCore
      echarts={echarts}
      option={option}
      onEvents={onEvents}
      opts={{ renderer: 'svg' }}
      style={{ height: 280 }}
    />
  );
}
