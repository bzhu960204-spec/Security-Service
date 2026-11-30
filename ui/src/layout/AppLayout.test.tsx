import { describe, expect, it } from 'vitest';
import { renderApp } from '../test/renderApp';

const expectedMenu = [
  '总览',
  '病毒查杀',
  '合规检查',
  '启动项',
  '性能体检',
  '程序管控',
  '网络防火墙',
  '软件中心',
  'U盘/外设',
  '浏览器防护',
  '日志报表',
  '设置',
  '关于',
];

describe('AppLayout', () => {
  it('renders the thirteen menu items in order', () => {
    const { getAllByRole } = renderApp();

    const labels = getAllByRole('menuitem').map((item) => item.textContent);

    expect(labels).toEqual(expectedMenu);
  });

  it('shows the placeholder text for a page that is not implemented yet', () => {
    const { getByText } = renderApp('/defender');

    expect(getByText('病毒查杀：将在 M1/M2 中实现')).toBeInTheDocument();
  });

  it('shows the 404 page with a link back to the overview for unknown routes', () => {
    const { getByText } = renderApp('/no-such-page');

    expect(getByText('页面不存在')).toBeInTheDocument();
    expect(getByText('返回总览')).toBeInTheDocument();
  });
});
