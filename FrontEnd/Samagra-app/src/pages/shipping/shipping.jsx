import React, { useEffect } from "react";
import fetch from fetch;
return  function shipping()
{


    const user=JSON.stringify({
  "users": [
    {
      "id": 101,
      "fullName": "Rahul Sharma",
      "email": "rahul.sharma@example.com",
      "role": "Admin",
      "department": "Records Management",
      "isActive": true,
      "createdAt": "2025-03-12T10:15:00Z",
      "lastLoginAt": "2026-11-01T09:42:00Z",
      "permissions": ["Document.Read", "Document.Write", "Document.Delete", "User.Manage"]
    },
    {
      "id": 102,
      "fullName": "Priya Verma",
      "email": "priya.verma@example.com",
      "role": "Editor",
      "department": "Compliance",
      "isActive": true,
      "createdAt": "2025-06-20T08:00:00Z",
      "lastLoginAt": "2026-10-30T14:10:00Z",
      "permissions": ["Document.Read", "Document.Write"]
    },
    {
      "id": 103,
      "fullName": "Amit Patel",
      "email": "amit.patel@example.com",
      "role": "Viewer",
      "department": "Legal",
      "isActive": false,
      "createdAt": "2024-11-05T12:30:00Z",
      "lastLoginAt": null,
      "permissions": ["Document.Read"]
    }
  ],
  "totalCount": 3,
  "page": 1,
  "pageSize": 20
})
    useEffect(()=>{
 fetch("")

    },[])

    user.Map(x=> (<l1>{X.fullName}</l1>)
}