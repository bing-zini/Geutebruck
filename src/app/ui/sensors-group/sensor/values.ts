import { IConfirmationDialogOptions } from '@geutebrueck/shared/appearance/confirmation-dialog';
import { Sensor } from '@geutebrueck/shared/remote-plugins';

export const Texts = {
  mediaChannelStates: {
    enabled: 'Enabled',
    disabled: 'Disabled',
  },
  toggleMediaChannelStateButtonTooltip:
    'Device does not provide sensor or no media channel is selected.',
  ptz: {
    supported: 'Sensor supports PTZ',
    notSupported: 'Sensor does not support PTZ',
    unknown: 'It is not known whether the sensor supports PTZ',
  },
  labels: {
    mediaChannels: 'Media Channels',
    mediaChannelState: 'Mediachannel state',
    ptzControl: 'PTZ control',
    metaDataControl: 'Send metadata',
  },
  tooltips: {
    createMediaChannel: 'Create new media channel',
    unlinkMediaChannel: 'Disconnect media channel from sensor/module',
  },
};

export const SyncDialogOptions: IConfirmationDialogOptions = {
  title: 'Sync Sensors',
  message: 'Do you want to sync all sensors?',
  confirmLabel: 'Confirm',
  declineLabel: 'Cancel',
};

export function getNextOpenIds(sensors: Sensor[], maxCount: number): number[] {
  const allIDs = new Set<number>();
  for (let i = 0; i < maxCount; i++) {
    allIDs.add(i);
  }

  for (const sensor of sensors) {
    allIDs.delete(sensor.id);
  }

  return Array.from(allIDs);
}

export function getNextOpenId(
  sensors: Sensor[],
  maxCount: number
): number | undefined {
  sensors.sort((prev: Sensor, next: Sensor) => prev.id - next.id);

  for (let index = 0; index < maxCount; index++) {
    if (sensors[index]?.id !== index) return index;
  }

  return undefined;
}

export function getNewSensorName(deviceName: string, newSensorId: number) {
  return `${deviceName} 00${newSensorId + 1}`;
}
