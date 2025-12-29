import { signal } from '@angular/core';
import { FormBuilder } from '@angular/forms';
import {
  Sensor,
} from '@geutebrueck/shared/remote-plugins';
import {
  TestSetup,
  sharedTestSetup
} from '@geutebrueck/shared/utils-helper';
import { fireEvent, screen } from '@testing-library/angular';
import { ConfigFacade } from '../../config.facade.service';
import { SensorsGroupComponent } from './sensors-group.component';
import { MAX_SENSOR_COUNT } from './values';

async function setup(
  componentProperties?: Partial<SensorsGroupComponent>
): Promise<{
  componentSetup: TestSetup<SensorsGroupComponent>;
}> {
  return {
    componentSetup: await sharedTestSetup<SensorsGroupComponent>(
      SensorsGroupComponent,
      [SensorsGroupComponent],
      [FormBuilder, ConfigFacade],
      componentProperties
    ),
  };
}

function generateSensors(count: number): Sensor[] {
  return new Array(count).fill(1).map((_, index) => {
    return {
      id: index,
      imageModuleID: `${index} - imageModuleID`,
      mediaChannel: undefined,
      name: `${index} - name`,
      ptzControl: false,
      sendMetaData: true,
      streamingBehaviourSettings: { type: 'Single' },
    } as Sensor;
  });
}

describe('SensorsGroupComponent', () => {
  it('should create', async () => {
    const { componentSetup } = await setup();
    expect(componentSetup.component).toBeTruthy();
  });

  it('should not create more than max allowed sensors', async () => {
    const sensors = signal<Sensor[]>(generateSensors(MAX_SENSOR_COUNT));
    const { componentSetup } = await setup({ sensors });

    const addButton = screen.getByTestId(
      'plugin_ui_streaming_behaviour_group-add_sensor_button'
    );
    expect(addButton).toBeDisabled();
    expect(componentSetup.component.sensors().length).toBe(5);
    expect(componentSetup.component.maxSensorsReached()).toBeTruthy();
  });
  it('should not be possible to delete last existing sensors', async () => {
    const sensors = signal<Sensor[]>(generateSensors(1));
    await setup({ sensors });
    const deleteButton = screen.queryByTestId(
      'plugin_ui_streaming_behaviour_group-tab-delete_sensor_button'
    );
    expect(deleteButton).toBeNull();
  });
  it('should be possible to delete sensors if more then one', async () => {
    const sensors = signal<Sensor[]>(generateSensors(2));
    const { componentSetup } = await setup({ sensors });
    componentSetup.fixture.detectChanges();
    const deleteButton = screen.queryByTestId(
      'plugin_ui_streaming_behaviour_group-tab-delete_sensor_button'
    );
    expect(deleteButton).not.toBeNull();
  });

  it('should disable sync button when only one sensor exists', async () => {
    const sensors = signal<Sensor[]>(generateSensors(1));
    const { componentSetup } = await setup({
      sensors,
      index: signal<number>(0),
    });
    componentSetup.fixture.detectChanges();
    const syncButton = screen.getByTestId(
      'plugin_ui_streaming_behaviour-sync_button'
    );
    expect(syncButton).toBeDisabled();
  });

  it('should show tooltip for switch', async () => {
    const sensors = signal<Sensor[]>(generateSensors(2));
    const { componentSetup } = await setup({ sensors });
    expect(componentSetup.component.syncTooltip()).toBe('');
  });
  it('should create tab with correct index', async () => {
    const sensors = signal<Sensor[]>(generateSensors(2));
    const { componentSetup } = await setup({ sensors });
    componentSetup.fixture.detectChanges();
    expect(screen.getAllByRole('tab')).toHaveLength(2);
    expect(screen.getByRole('tab', { name: 'Sensor 2' }));
  });

  it('should show "warning-icon" if switch is disabled ', async () => {
    const sensors = signal<Sensor[]>(generateSensors(1));
    const { componentSetup } = await setup({ sensors });
    componentSetup.fixture.detectChanges();
    fireEvent.click(
      screen.getByTestId('plugin_ui_streaming_behaviour-media_channel_switch')
    );
    screen.getByTestId('streaming-behaviour_mat-icon-warning');
  });
});
