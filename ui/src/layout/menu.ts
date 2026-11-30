import {
  AppstoreOutlined,
  AuditOutlined,
  ChromeOutlined,
  DashboardOutlined,
  FileSearchOutlined,
  GlobalOutlined,
  InfoCircleOutlined,
  LineChartOutlined,
  RocketOutlined,
  SafetyOutlined,
  SettingOutlined,
  ShopOutlined,
  UsbOutlined,
} from '@ant-design/icons';
import type { ComponentType } from 'react';

export interface MenuEntry {
  label: string;
  path: string;
  icon: ComponentType;
}

// 菜单顺序固定；布局和路由都从这个数组生成
export const menuEntries: readonly MenuEntry[] = [
  { label: '总览', path: '/', icon: DashboardOutlined },
  { label: '病毒查杀', path: '/defender', icon: SafetyOutlined },
  { label: '合规检查', path: '/compliance', icon: AuditOutlined },
  { label: '启动项', path: '/autostart', icon: RocketOutlined },
  { label: '性能体检', path: '/performance', icon: LineChartOutlined },
  { label: '程序管控', path: '/apps', icon: AppstoreOutlined },
  { label: '网络防火墙', path: '/network', icon: GlobalOutlined },
  { label: '软件中心', path: '/software', icon: ShopOutlined },
  { label: 'U盘/外设', path: '/devices', icon: UsbOutlined },
  { label: '浏览器防护', path: '/browser', icon: ChromeOutlined },
  { label: '日志报表', path: '/events', icon: FileSearchOutlined },
  { label: '设置', path: '/settings', icon: SettingOutlined },
  { label: '关于', path: '/about', icon: InfoCircleOutlined },
];
