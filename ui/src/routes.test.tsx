import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { renderApp } from './test/renderApp';

describe('routing', () => {
  it('shows the mock version after clicking the About menu item', async () => {
    renderApp();

    await userEvent.click(screen.getByText('关于'));

    expect(await screen.findByText('0.1.0-mock', {}, { timeout: 3000 })).toBeInTheDocument();
  });
});
