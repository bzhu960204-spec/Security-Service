import { useEffect } from 'react';
import { useNavigate } from 'react-router';
import { apiClient } from '../api';
import { menuEntries } from './menu';

/**
 * shell.navigate 只接受应用内路由：以单个 / 开头、且在路由表（菜单）中存在。
 * 外部 URL、协议相对地址（//host）和未知路径一律忽略。
 */
export function isAppRoute(path: unknown): path is string {
  return (
    typeof path === 'string' &&
    path.startsWith('/') &&
    !path.startsWith('//') &&
    menuEntries.some((entry) => entry.path === path)
  );
}

/** 在 AppLayout 中调用一次：Desktop 要求跳转时（点击系统通知）切换到对应页面 */
export function useShellNavigation(): void {
  const navigate = useNavigate();

  useEffect(
    () =>
      apiClient.onNavigate((path) => {
        if (isAppRoute(path)) {
          void navigate(path);
        }
      }),
    [navigate],
  );
}
