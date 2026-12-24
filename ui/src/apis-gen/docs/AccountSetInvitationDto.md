
# AccountSetInvitationDto


## Properties

Name | Type
------------ | -------------
`id` | string
`phone` | string
`name` | string
`email` | string
`roleId` | string
`roleName` | string
`status` | number
`expired` | boolean
`token` | string
`createdAt` | Date
`expiresAt` | Date

## Example

```typescript
import type { AccountSetInvitationDto } from ''

// TODO: Update the object below with actual values
const example = {
  "id": null,
  "phone": null,
  "name": null,
  "email": null,
  "roleId": null,
  "roleName": null,
  "status": null,
  "expired": null,
  "token": null,
  "createdAt": null,
  "expiresAt": null,
} satisfies AccountSetInvitationDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as AccountSetInvitationDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


