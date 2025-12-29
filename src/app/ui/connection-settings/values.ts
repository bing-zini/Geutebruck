import {
  ConnectionString,
  DeviceConnectionStatus,
  DeviceConnectionStatuses,
} from '@geutebrueck/shared/remote-plugins';

export const Texts = {
  labels: {
    component: 'AI Bridge Connection Settings',
    connectionString: 'AI Bridge IP Address',
    port: 'HTTPS PORT',
    rtspPort: 'Service Port',
  },
  tooltips: {
    deviceInterface: 'No available device',
    fastURLToolTip:
      'If you insert an URL such as <http/https>://<domain>:<port> the protocol and port will be filled in automatically.',
  },
};

export const ConnectionStatusTexts = {
  success: 'Connection successful.',
  successButUnknownHeads:
    'Connection successful but no information about available heads',
  feedbackNotSupported: 'Device does not support feedback.',
  notReachable: 'Device not reachable.',
  invalidCredentials: 'Invalid credentials.',
  invalidCertificate: 'Invalid certificate.',
  unknownError: 'Unknown error appeared while trying to connect to device',
};

export function GetStatusText(status: DeviceConnectionStatus) {
  switch (status) {
    case DeviceConnectionStatuses.Success:
      return ConnectionStatusTexts.success;
    case DeviceConnectionStatuses.SuccessButUnknownHeads:
      return ConnectionStatusTexts.successButUnknownHeads;
    case DeviceConnectionStatuses.FeedbackNotSupported:
      return ConnectionStatusTexts.feedbackNotSupported;
    case DeviceConnectionStatuses.NotReachable:
      return ConnectionStatusTexts.notReachable;
    case DeviceConnectionStatuses.InvalidCredentials:
      return ConnectionStatusTexts.invalidCredentials;
    case DeviceConnectionStatuses.InvalidCertificate:
      return ConnectionStatusTexts.invalidCertificate;
    case DeviceConnectionStatuses.UnknownError:
      return ConnectionStatusTexts.unknownError;
    default:
      return ConnectionStatusTexts.unknownError;
  }
}

// eslint-disable-next-line no-useless-escape
export const URL_PATTERN =
  /^(http|https):\/\/([\w\-.]+):([1-9][0-9]{0,4}|[1-5][0-9]{4}|6[0-4][0-9]{3}|65[0-4][0-9]{2}|655[0-2][0-9]|6553[0-5])$/;

export function urlValid(value: ConnectionString): boolean {
  const url = `${value.protocol.toLowerCase()}://${value.host}:${value.port}`;

  return URL_PATTERN.test(url);
}
