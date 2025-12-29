import { FormBuilder } from '@angular/forms';

import { sharedTestSetup, TestSetup } from '@geutebrueck/shared/utils-helper';
import { fireEvent, screen } from '@testing-library/angular';

import { signal } from '@angular/core';
import {
  ConnectionFeedback,
  ConnectionString,
  DEFAULT_PROTOCOL_PORTS,
  DeviceConnectionStatuses,
  ProtocolTypes,
} from '@geutebrueck/shared/remote-plugins';
import { ConfigFacade } from '../../config.facade.service';
import { ConnectionSettingsComponent } from './connection-settings.component';

async function setup(
  componentProperties?: Partial<ConnectionSettingsComponent>
): Promise<{
  componentSetup: TestSetup<ConnectionSettingsComponent>;
}> {
  return {
    componentSetup: await sharedTestSetup<ConnectionSettingsComponent>(
      ConnectionSettingsComponent,
      [ConnectionSettingsComponent],
      [FormBuilder, ConfigFacade],
      componentProperties
    ),
  };
}

describe('ConnectionSettingsComponent', () => {
  it('should create', async () => {
    const { componentSetup } = await setup();
    expect(componentSetup.component).toBeTruthy();
  });

  it('should have default values', async () => {
    await setup();

    const portInputValue = +(screen.getByLabelText('PORT') as any).value;
    expect(portInputValue).toBe(DEFAULT_PROTOCOL_PORTS.HTTP);
  });

  it('should change ConnectionSettings on input', async () => {
    const { componentSetup } = await setup();
    const INPUTS = {
      connectionString: {
        protocol: 'http',
        host: 'localhost',
        port: 80,
      },
      rtspPort: 554,
      username: 'USERNAME',
      password: 'PASSWORD',
    };

    const connectionStringInput = screen.getByLabelText(/Connection String/s);
    fireEvent.input(connectionStringInput, {
      target: { value: INPUTS.connectionString.host },
    });
    const usernameInput = screen.getByLabelText(/Username/s);
    fireEvent.input(usernameInput, {
      target: { value: INPUTS.username },
    });
    const passwordInput = screen.getByLabelText(/Password/s);
    fireEvent.input(passwordInput, {
      target: { value: INPUTS.password },
    });
    await new Promise((res) => setTimeout(res, 1000));
    const settings = componentSetup.component.settings();
    expect(settings.connectionString).toStrictEqual({
      host: INPUTS.connectionString.host,
      port: INPUTS.connectionString.port,
      protocol: INPUTS.connectionString.protocol,
    } as ConnectionString);
    expect(settings.password).toBe(INPUTS.password);
    expect(settings.rtspPort).toBe(INPUTS.rtspPort);
    expect(settings.username).toBe(INPUTS.username);
  });

  it("should have 'http' & 'https' protocols to switch", async () => {
    await setup();

    const protocolHttp = screen.getByText(ProtocolTypes.HTTP);
    const protocolHttps = screen.getByText(ProtocolTypes.HTTPS);

    expect(protocolHttp).toBeVisible();
    expect(protocolHttps).toBeVisible();
  });

  it('should change port on protocol switch', async () => {
    const { componentSetup } = await setup();
    const host = 'localhost';

    fireEvent.click(screen.getByText(ProtocolTypes.HTTPS));

    const connectionStringInput = screen.getByLabelText(/Connection String/s);
    fireEvent.input(connectionStringInput, { target: { value: host } });

    componentSetup.fixture.detectChanges();
    const portInputValue = +(screen.getByLabelText('PORT') as any).value;

    expect(portInputValue).toBe(DEFAULT_PROTOCOL_PORTS.HTTPS);
  });

  it('should have rtsp port input field', async () => {
    await setup();
    screen.getByTestId('plugin_ui_connection_settings-plugin_ui_port_rtsp');
  });

  it('should have username input field', async () => {
    await setup();
    screen.getByTestId('plugin_ui_connection_settings-plugin_ui_name');
  });

  it('should have password input field', async () => {
    await setup();
    screen.getByTestId('plugin_ui_connection_settings-plugin_ui_password');
  });

  it('should have Connection String input field', async () => {
    await setup();
    screen.getByTestId('plugin_ui_connection_settings-plugin_combined_string');
  });

  it('should prefer port from connection string', async () => {
    const INPUT = {
      connectionString: {
        protocol: ProtocolTypes.HTTPS,
        host: 'localhost',
        port: 1234,
      },
      password: '',
      rtspPort: 3,
      username: '',
    };
    const { componentSetup } = await setup();
    const connectionStringInput = screen.getByTestId(
      'plugin_ui_combined_string-input'
    ) as any;
    fireEvent.input(connectionStringInput, {
      target: {
        value: `http://${INPUT.connectionString.host}:${INPUT.connectionString.port}`,
      },
    });
    componentSetup.fixture.detectChanges();
    await new Promise((res) => setTimeout(res, 1000));
    expect(componentSetup.component.connectionString().host).toBe(
      INPUT.connectionString.host
    );
  });

  it('should use protocol port if string port is not valid', async () => {
    const { componentSetup } = await setup();

    const host = 'localhost';
    const port = 'abc';

    componentSetup.fixture.detectChanges();

    const connectionStringInput = screen.getByLabelText(/Connection String/s);
    fireEvent.input(connectionStringInput, {
      target: { value: `${host}:${port}` },
    });

    const portInputValue = +(screen.getByLabelText('PORT') as any).value;
    expect(portInputValue).toBe(DEFAULT_PROTOCOL_PORTS.HTTP);
  });
});

describe('Connection State title-suffix', () => {
  it('should not show status icon and tooltip, if state is unknown', async () => {
    const feedback = signal<ConnectionFeedback>({
      connectionState: 'unknown',
      errorMessages: [''],
      status: DeviceConnectionStatuses.FeedbackNotSupported,
    });
    const { componentSetup } = await setup({ feedback });
    expect(componentSetup.component.connectionStateTooltipDisabled()).toBe(
      true
    );
  });
  it('should show success state ', async () => {
    const feedback = signal<ConnectionFeedback>({
      connectionState: 'success',
      errorMessages: [''],
      status: DeviceConnectionStatuses.Success,
    });
    const { componentSetup } = await setup({
      feedback,
    });
    expect(
      screen.getByTestId(
        'plugin_ui_connection_settings-connection_state_success_icon'
      )
    );
    expect(componentSetup.component.connectionStateTooltipDisabled()).toBe(
      false
    );
  });
  it('should show error state ', async () => {
    const feedback = signal<ConnectionFeedback>({
      connectionState: 'error',
      errorMessages: [''],
      status: DeviceConnectionStatuses.InvalidCredentials,
    });
    const { componentSetup } = await setup({ feedback });
    expect(
      screen.getByTestId(
        'plugin_ui_connection_settings-connection_state_error_icon'
      )
    );
    expect(componentSetup.component.connectionStateTooltipDisabled()).toBe(
      false
    );
  });
  it('should give tooltip a value, if state is given', async () => {
    const feedback = signal<ConnectionFeedback>({
      connectionState: 'error',
      errorMessages: [],
      status: DeviceConnectionStatuses.InvalidCredentials,
    });
    const { componentSetup } = await setup({ feedback });
    expect(componentSetup.component.connectionStateTooltip()).toBe(
      'Invalid credentials.'
    );
  });
});

describe('Connection State Loading Bar', () => {
  it('should display loading bar when countdown is running', async () => {
    const requestingfeedback = signal<boolean>(true);
    const { componentSetup } = await setup({ requestingfeedback });
    expect(componentSetup.component.progressbarActive()).toBe(true);
    expect(screen.getByTestId('plugin_ui_area-loading_bar'));
  });
  it('should display loading bar as buffer when countdown is running', async () => {
    const requestingfeedback = signal<boolean>(true);
    const { componentSetup } = await setup({ requestingfeedback });
    expect(componentSetup.component.progressBarMode()).toBe('buffer');
  });

  it('should not display loading bar when not requesting feedback or countdown is inactive', async () => {
    const requestingfeedback = signal<boolean>(false);
    await setup({ requestingfeedback });
    expect(screen.queryByTestId('plugin_ui_area-loading_bar')).toBeNull();
  });
});
