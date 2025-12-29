import { FormBuilder } from '@angular/forms';
import { EssentialSettings } from '@geutebrueck/shared/remote-plugins';
import { TestSetup, sharedTestSetup } from '@geutebrueck/shared/utils-helper';
import { fireEvent, screen } from '@testing-library/angular';
import { ConfigFacade } from '../../config.facade.service';
import { EssentialSettingsComponent } from './essential-settings.component';
import { TEXTS } from './values';

async function setup(
  componentProperties?: Partial<EssentialSettingsComponent>
): Promise<{
  componentSetup: TestSetup<EssentialSettingsComponent>;
}> {
  return {
    componentSetup: await sharedTestSetup<EssentialSettingsComponent>(
      EssentialSettingsComponent,
      [EssentialSettingsComponent],
      [FormBuilder, ConfigFacade],
      componentProperties
    ),
  };
}

const texts = TEXTS;
describe('EssentialSettingsComponent', () => {
  it('should create', async () => {
    const { componentSetup } = await setup();
    expect(componentSetup.component).toBeTruthy();
  });

  it('should emit values on input', async () => {
    const INPUT: EssentialSettings = {
      deviceName: 'TestName',
      server: 'TestServer',
    };
    const { componentSetup } = await setup();
    const deviceNameInput = screen.getByLabelText(texts.labels.nameInput);
    fireEvent.input(deviceNameInput, {
      target: { value: INPUT.deviceName },
    });
    const serverNameInput = screen.getByLabelText(texts.labels.serverInput);
    fireEvent.input(serverNameInput, {
      target: { value: INPUT.server },
    });
    expect(componentSetup.component.essentials()).toStrictEqual(INPUT);
    expect(componentSetup.component.essentials().deviceName).toStrictEqual(
      INPUT.deviceName
    );
    expect(componentSetup.component.essentials().server).toStrictEqual(
      INPUT.server
    );
  });

  it('should have servername input field', async () => {
    await setup();
    expect(screen.getByLabelText('Name')).toBeInTheDocument();
  });

  it('should have hostadress input field', async () => {
    await setup();
    expect(screen.getByLabelText('Server')).toBeInTheDocument();
  });
});
