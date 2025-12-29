import { CommonModule } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  Input,
  signal,
} from '@angular/core';
import { FormsModule, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';

import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { MatTooltipModule } from '@angular/material/tooltip';
import { ConfirmationDialogModule } from '@geutebrueck/shared/appearance/confirmation-dialog';

import {
  DEFAULT_SENSOR,
  MediaChannel,
  PluginUiAreaComponent,
  PluginUiNameComponent,
  Sensor,
} from '@geutebrueck/shared/remote-plugins';
import { ConfigFacade } from '../../../config.facade.service';
import { SyncDialogOptions, Texts } from './values';

@Component({
  selector: 'gb-sensor',
  standalone: true,
  imports: [
    CommonModule,
    PluginUiAreaComponent,
    PluginUiNameComponent,
    MatSlideToggleModule,
    ReactiveFormsModule,
    FormsModule,
    MatInputModule,
    MatFormFieldModule,
    MatIconModule,
    MatTooltipModule,
    MatButtonModule,
    MatSelectModule,
    ConfirmationDialogModule,
  ],
  templateUrl: './sensor.component.html',
  styleUrls: ['./sensor.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SensorComponent {
  private readonly _configFacade = inject(ConfigFacade);
  readonly texts = Texts;
  readonly syncDialogOptions = SyncDialogOptions;
  readonly sensor = signal<Sensor>({ ...DEFAULT_SENSOR });
  readonly mediaChannel = computed(() => this.sensor().mediaChannel);
  readonly availableChannels = computed(() => {
    const current = this.mediaChannel();
    const unused = this._configFacade.unusedMediaChannels();
    return current && !unused.find((x) => x.id === current.id)
      ? [...unused, current]
      : [...unused];
  });
  readonly creatingMediaChannel = this._configFacade.creatingMediaChannel;
  readonly syncDisabled = this._configFacade.syncDisabled;
  readonly isStateToggelingEnabled = signal(true);
  @Input() set value(sensor: Sensor) {
    this.sensor.set(sensor);
  }

  private updateSensor(update: Partial<Sensor>) {
    this._configFacade.updateSensor(this.sensor().id, update);
  }

  mediaChannelStateToggled(active: boolean) {
    const mediaChannel = this.mediaChannel();
    if (mediaChannel)
      this.updateSensor({ mediaChannel: { ...mediaChannel, active } });
  }

  sensorNameChanged(name: string) {
    this.updateSensor({ name });
  }
  mediaChannelSelected(mediaChannel: MediaChannel | undefined) {
    const sensor = this.sensor();
    const current = this.mediaChannel();
    const channels: MediaChannel[] = [];

    if (current && mediaChannel && current.id === mediaChannel.id) return;
    if (current) {
      current.source = undefined;
      channels.push(current);
      this._configFacade.updateMediaChannel(current);
    }
    if (mediaChannel) {
      mediaChannel.source = sensor.imageModuleID;
      channels.push(mediaChannel);
    }

    this._configFacade.updateMediaChannelsLocal(channels);
    this.updateSensor({ mediaChannel });
  }
  onSyncSettings(): void {
    this._configFacade.syncSensorSettings(this.sensor());
  }
  removeMediaChannel() {
    const current = this.sensor().mediaChannel;
    if (current) {
      this._configFacade.updateMediaChannel({
        ...current,
        source: undefined,
      });
      this._configFacade.updateMediaChannelsLocal([current]);
    }
    this.updateSensor({ mediaChannel: undefined });
  }
  createMediaChannel() {
    const name = `${this.sensor().name}`;
    const source = this.sensor().imageModuleID;
    this._configFacade.createMediaChannel({ active: true, name, source });
  }
}
