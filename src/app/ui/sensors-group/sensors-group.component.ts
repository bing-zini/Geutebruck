import { CommonModule } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  ViewChild,
  ViewEncapsulation,
  computed,
  effect,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatTabGroup, MatTabsModule } from '@angular/material/tabs';
import { MatTooltipModule } from '@angular/material/tooltip';
import {
  PluginUiAreaComponent,
  Sensor,
} from '@geutebrueck/shared/remote-plugins';
import { SortByOrderPipe } from '@geutebrueck/shared/utils-helper';
import { ConfigFacade } from '../../config.facade.service';
import { SensorComponent } from './sensor/sensor.component';
import { getNewSensorName, getNextOpenId } from './sensor/values';
import { MAX_SENSOR_COUNT } from './values';

@Component({
  selector: 'gb-sensors-group',
  standalone: true,
  imports: [
    CommonModule,
    ReactiveFormsModule,
    PluginUiAreaComponent,
    MatTabsModule,
    MatIconModule,
    MatTooltipModule,
    MatButtonModule,
    SortByOrderPipe,
    SensorComponent,
  ],
  providers: [SortByOrderPipe],
  templateUrl: './sensors-group.component.html',
  styleUrls: ['./sensors-group.component.scss'],
  encapsulation: ViewEncapsulation.None,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SensorsGroupComponent {
  private readonly _configFacade = inject(ConfigFacade);
  @ViewChild('matTabGroup', { static: true }) matTabGroup: MatTabGroup =
    {} as MatTabGroup;

  readonly maxSensorsReached = computed(
    () => this.sensors().length >= MAX_SENSOR_COUNT
  );
  readonly id = this._configFacade.id;
  readonly index = this._configFacade.sensorIndex;
  readonly addButtonTooltip = signal('');
  readonly addButtonTooltipDisabled = signal(false);
  readonly syncTooltip = signal('');
  readonly sensors = this._configFacade.sensors;
  readonly sensorsView = signal<Sensor[]>([]);
  readonly mediaChannels = this._configFacade.mediaChannels;

  readonly requestingFeedback = this._configFacade.requestingFeedback;
  readonly updatingSettings = this._configFacade.updatingSettings;
  readonly creatingSensors = this._configFacade.creatingSensors;
  readonly deletingSensor = this._configFacade.deletingSensor;

  readonly getSensor = (sensorId: number) => {
    return this.sensors().find((sensor) => sensor.id === sensorId);
  };
  constructor() {
    this._configFacade.refreshSensorGroup$
      .pipe(takeUntilDestroyed())
      .subscribe(() => this.updateView());

    effect(
      () => {
        if (this.sensors().length !== this.sensorsView().length)
          this.updateView();
      },
      { allowSignalWrites: true }
    );

    const all = true;
    this._configFacade.fetchMediaChannels(all);
  }

  private updateView() {
    const sensors = [...this.sensors().sort((x, y) => x.id - y.id)];
    if (sensors) this.sensorsView.set(sensors);
  }

  sensorSelected(index: number) {
    this._configFacade.sensorIndex.set(index);
  }
  addSensor() {
    const newSensorId = getNextOpenId(this.sensors(), MAX_SENSOR_COUNT);
    if (newSensorId === undefined) return;
    const deviceName = this._configFacade.essentialSettings().deviceName;
    const newSensorName = getNewSensorName(deviceName, newSensorId);

    this._configFacade.createSensor(newSensorName, newSensorId);
  }
  deleteSensor(id: number) {
    const sensor = this.sensors().find((sensor) => sensor.id === id);
    if (!sensor) return;
    this._configFacade.deleteSensor(sensor);
  }
}
