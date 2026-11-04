import { Empty } from 'antd';

interface PlaceholderPageProps {
  title: string;
}

export function PlaceholderPage({ title }: PlaceholderPageProps) {
  return <Empty description={`${title}：将在 M1/M2 中实现`} />;
}
