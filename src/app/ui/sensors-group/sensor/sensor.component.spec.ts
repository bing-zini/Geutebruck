import { signal } from '@angular/core';
import { FormBuilder } from '@angular/forms';
import {
  Sensor,
} from '@geutebrueck/shared/remote-plugins';
import { sharedTestSetup, TestSetup } from '@geutebrueck/shared/utils-helper';
import { fireEvent, screen } from '@testing-library/angular';
import { ConfigFacade } from '../../../config.facade.service';
import { SensorComponent } from './sensor.component';

async function setup(componentProperties?: Partial<SensorComponent>): Promise<{
  componentSetup: TestSetup<SensorComponent>;
}> {
  return {
    componentSetup: await sharedTestSetup<SensorComponent>(
      SensorComponent,
      [SensorComponent],
      [FormBuilder, ConfigFacade],
      componentProperties
    ),
  };
}

function genereateSensor(mediaChannel: boolean): Sensor {
  return {
    id: 1,
    imageModuleID: '1',
    mediaChannel: mediaChannel
      ? {
          id: `name - 1`,
          active: false,
          name: `name - 1`,
          source: undefined,
          description: `description - 1`,
        }
      : undefined,
    name: 'name',
    ptzControl: false,
    sendMetaData: false,
    streamingBehaviourSettings: { type: 'Single' },
  };
}
describe('SensorComponent', () => {
  it('should create', async () => {
    const { componentSetup } = await setup();
    expect(componentSetup.component).toBeTruthy();
  });


  it('should disable sync button on right condition', async () => {
    await setup({ syncDisabled: signal<boolean>(true) });

    const syncButton = screen.getByTestId(
      'plugin_ui_streaming_behaviour-sync_button'
    );
    expect(syncButton).toBeDisabled();
  });
  it('should enable sync button on right condition', async () => {
    await setup({ syncDisabled: signal<boolean>(false) });
    const syncButton = screen.getByTestId(
      'plugin_ui_streaming_behaviour-sync_button'
    );
    expect(syncButton).toBeEnabled();
  });

  it('should disable switch, if no mediachannel is available', async () => {
    const { componentSetup } = await setup();
    componentSetup.component.sensor.set(genereateSensor(false));
    componentSetup.fixture.detectChanges();
    const channelSwitch = screen.getAllByRole('switch')[0];

    expect(channelSwitch).toBeDisabled();
  });

  it('should change value from switch, if switch is enabled', async () => {
    const { componentSetup } = await setup();
    componentSetup.component.sensor.set(genereateSensor(true));
    const channelSwitch = screen.getAllByRole('switch')[0];

    expect(channelSwitch).toBeDisabled();
    expect(componentSetup.component.sensor().mediaChannel?.active).toBe(false);
    fireEvent.click(channelSwitch);
    expect(channelSwitch).toBeEnabled();
  });

});
