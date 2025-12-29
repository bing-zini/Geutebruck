import { screen } from '@testing-library/angular';
import { setup } from './aibridge.component.spec.helper';

describe('AIBridgeComponent', () => {
  it('should create', async () => {
    const { componentSetup } = await setup();
    expect(componentSetup.component).toBeTruthy();
  });

  it('should contain connection-settings', async () => {
    await setup();
    expect(screen.getByTestId('connection-settings')).toBeInTheDocument();
  });

  it('should contain essential-settings', async () => {
    await setup();
    expect(screen.getByTestId('essential-settings')).toBeInTheDocument();
  });
  it('should contain Streaming Behaviour Group', async () => {
    await setup();
    expect(screen.getByTestId('streaming-behaviour-group')).toBeInTheDocument();
  });
});
