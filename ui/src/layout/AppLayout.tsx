import { Layout, Menu, Space } from 'antd';
import { createElement } from 'react';
import { Link, Outlet, useLocation } from 'react-router';
import { useServerNotifications } from '../api/notifications';
import { SafetyBanner } from '../safety/SafetyBanner';
import { menuEntries } from './menu';
import { PanicButton } from './PanicButton';
import { useShellNavigation } from './shellNavigation';

const { Header, Sider, Content } = Layout;

const menuItems = menuEntries.map((entry) => ({
  key: entry.path,
  icon: createElement(entry.icon),
  label: <Link to={entry.path}>{entry.label}</Link>,
}));

export function AppLayout() {
  const { pathname } = useLocation();
  const selectedKeys = menuEntries.some((entry) => entry.path === pathname) ? [pathname] : [];
  useServerNotifications();
  useShellNavigation();

  return (
    <Layout style={{ minHeight: '100vh' }}>
      <Header style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between' }}>
        <span style={{ color: '#fff', fontSize: 18, fontWeight: 600 }}>🛡 壁垒 Bulwark</span>
        <Space>
          <SafetyBanner />
          <PanicButton />
        </Space>
      </Header>
      <Layout>
        <Sider width={200} theme="light">
          <Menu mode="inline" selectedKeys={selectedKeys} items={menuItems} />
        </Sider>
        <Content style={{ padding: 24 }}>
          <Outlet />
        </Content>
      </Layout>
    </Layout>
  );
}
