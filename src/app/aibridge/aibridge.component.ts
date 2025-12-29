import { CommonModule } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  ViewEncapsulation,
  effect,
  inject,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ReactiveFormsModule } from '@angular/forms';
import { MatIconModule } from '@angular/material/icon';
import { GBTheme, ThemingService } from '@geutebrueck/shared/appearance';
import {
  DeviceActionResponse,
  DeviceActionTypes,
  DeviceFeedback,
  MediaChannel,
  PluginSettings,
  RemotePluginsSharedService,
  ResponseCreateMediaChannel,
  ResponseCreateSensor,
  ResponseCreateSensors,
  ResponseDeleteSensor,
  ResponseGetDeviceFeedBack,
  ResponseGetMediaChannels,
  ResponseUpdateDeviceSettings,
  ResponseUpdateMediaChannel,
  Sensor,
} from '@geutebrueck/shared/remote-plugins';
import { ConfigFacade } from '../config.facade.service';
import { ConnectionSettingsComponent } from '../ui/connection-settings/connection-settings.component';
import { EssentialSettingsComponent } from '../ui/essential-settings/essential-settings.component';
import { SensorsGroupComponent } from '../ui/sensors-group/sensors-group.component';

@Component({
  selector: 'gb-aibridge',
  standalone: true,
  imports: [
    CommonModule,
    ReactiveFormsModule,
    ConnectionSettingsComponent,
    EssentialSettingsComponent,
    SensorsGroupComponent,
    MatIconModule,
  ],
  providers: [ConfigFacade],
  templateUrl: './aibridge.component.html',
  styleUrls: ['./aibridge.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  encapsulation: ViewEncapsulation.None,
})
export class AIBridgeComponent {
  private readonly _api = inject(RemotePluginsSharedService);
  private readonly _configFacade = inject(ConfigFacade);

  constructor() {
    //Apply Geutebrück theming.
    ThemingService.init(GBTheme.DARK);
    this.connectSharedService();

    effect(
      () => {
        const settings = this._configFacade.settings();
        if (!settings) return;
        this._configFacade.returnChannelOpen = true;
        this._configFacade.isUpdatingSettings(true);
        this._api.deviceActionDispatcher.UpdateDeviceSettings(settings);
      },
      { allowSignalWrites: true }
    );
  }

  private connectSharedService(): void {
    this._api.deviceData$
      .pipe(takeUntilDestroyed())
      .subscribe((response: DeviceActionResponse | undefined) => {
        if (!response) return;
        switch (response.type) {
          case DeviceActionTypes.GET_DEVICE_FEEDBACK:
            this.handlerDeviceFeedback(
              (response as ResponseGetDeviceFeedBack).deviceFeedback
            );
            break;
          case DeviceActionTypes.UPDATE_DEVICE_SETTINGS:
            this.handlerDeviceSettings(
              (response as ResponseUpdateDeviceSettings).settings
            );
            break;
          case DeviceActionTypes.CREATE_SENSOR:
            this.handlerCreatedSensor(
              (response as ResponseCreateSensor).sensor
            );
            break;
          case DeviceActionTypes.CREATE_SENSORS:
            this.handlerCreatedSensors(
              (response as ResponseCreateSensors).sensors
            );
            break;
          case DeviceActionTypes.DELETE_SENSOR:
            this.handlerDeletedSensor(
              (response as ResponseDeleteSensor).sensorId
            );
            break;

          case DeviceActionTypes.GET_MEDIA_CHANNELS:
            this.handlerGetMediaChannels(
              (response as ResponseGetMediaChannels).mediaChannels
            );
            break;
          case DeviceActionTypes.CREATE_MEDIA_CHANNEL:
            this.handlerCreateMediaChannel(
              (response as ResponseCreateMediaChannel).mediaChannel
            );
            break;
          case DeviceActionTypes.UPDATE_MEDIA_CHANNEL:
            this.handlerUpdateMediaChannel(
              (response as ResponseUpdateMediaChannel).mediaChannel
            );
            break;
          default:
            break;
        }
      });
  }
  private handlerGetMediaChannels(mediaChannels: MediaChannel[]) {
    this._configFacade.updateMediaChannels(mediaChannels);
  }
  private handlerDeviceSettings(settings: PluginSettings) {
    this._configFacade.isUpdatingSettings(false);
    if (this._configFacade.returnChannelOpen)
      this._configFacade.updateSettings(settings);
    this._api.deviceActionDispatcher.GetMediaChannels();
  }
  private handlerCreateMediaChannel(mediaChannel: MediaChannel) {
    this._api.deviceActionDispatcher.GetMediaChannels();
    this._configFacade.isCreatingMediaChannel(false);
    this._configFacade.addCreatedMediaChannel(mediaChannel);
  }
  private handlerUpdateMediaChannel(mediaChannel: MediaChannel) {
    this._api.deviceActionDispatcher.GetMediaChannels();
  }
  private handlerDeviceFeedback(deviceFeedback: DeviceFeedback) {
    this._configFacade.updateFeedback(deviceFeedback);
  }
  private handlerCreatedSensor(sensor: Sensor) {
    this._configFacade.addCreatedSensor(sensor);
  }
  private handlerCreatedSensors(sensors: Sensor[]) {
    this._configFacade.addCreatedSensors(sensors);
  }
  private handlerDeletedSensor(sensorId: number) {
    this._configFacade.removeDeletedSensor(sensorId);
  }
}
